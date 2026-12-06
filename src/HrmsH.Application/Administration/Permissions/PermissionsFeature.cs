using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Administration.Permissions;

/// <summary>One role × permission: what the code allows, the administrator's override and the result.</summary>
public sealed record PermissionCellDto(string Role, DefaultAccess Default, bool? Override, bool Effective, bool Locked);

public sealed record PermissionActionDto(string Action, string Key, int Endpoints, IReadOnlyList<PermissionCellDto> Cells);

public sealed record PermissionModuleDto(string Module, IReadOnlyList<PermissionActionDto> Actions);

public sealed record PermissionMatrixDto(IReadOnlyList<string> Roles, IReadOnlyList<PermissionModuleDto> Modules, int OverrideCount);

internal static class PermissionHospital
{
    public static int Require(ICurrentUserService user) =>
        user.HospitalId ?? throw new InvalidOperationException(Tr.T("Sign in to a hospital to manage its permissions."));
}

public sealed record GetPermissionMatrixQuery : IRequest<PermissionMatrixDto>;

public sealed class GetPermissionMatrixQueryHandler : IRequestHandler<GetPermissionMatrixQuery, PermissionMatrixDto>
{
    private readonly IPermissionCatalog _catalog;
    private readonly IPermissionOverrideStore _store;
    private readonly ICurrentUserService _user;

    public GetPermissionMatrixQueryHandler(IPermissionCatalog catalog, IPermissionOverrideStore store, ICurrentUserService user)
    {
        _catalog = catalog;
        _store = store;
        _user = user;
    }

    public async Task<PermissionMatrixDto> Handle(GetPermissionMatrixQuery r, CancellationToken ct)
    {
        var overrides = await _store.GetAsync(PermissionHospital.Require(_user), ct);
        var modules = PermissionMatrix.Modules.Select(m => new PermissionModuleDto(m,
            Enum.GetValues<PermissionAction>()
                .Select(a => PermissionMatrix.Key(m, a))
                .Where(k => _catalog.Endpoints.ContainsKey(k))
                .Select(k => new PermissionActionDto(k[(k.IndexOf('.') + 1)..], k, _catalog.Endpoints[k].Count,
                    PermissionMatrix.Roles.Select(role =>
                    {
                        var def = _catalog.DefaultFor(role, k);
                        var locked = PermissionMatrix.IsProtected(role, k);
                        bool? ov = !locked && overrides.TryGetValue((role, k), out var g) ? g : null;
                        return new PermissionCellDto(role, def, ov, ov ?? def != DefaultAccess.None, locked);
                    }).ToList()))
                .ToList()))
            .Where(m => m.Actions.Count > 0)
            .ToList();
        return new PermissionMatrixDto(PermissionMatrix.Roles, modules, overrides.Count);
    }
}

/// <summary>Allow (true), deny (false) or go back to the default (null) for one role and permission in the current hospital.</summary>
public sealed record SetRolePermissionCommand(string Role, string Permission, bool? Granted) : IRequest<PermissionCellDto>;

public sealed class SetRolePermissionCommandValidator : AbstractValidator<SetRolePermissionCommand>
{
    public SetRolePermissionCommandValidator()
    {
        RuleFor(x => x.Role).NotEmpty().Must(r => PermissionMatrix.Roles.Contains(r)).WithMessage(Tr.T("Unknown role."));
        RuleFor(x => x.Permission).NotEmpty().MaximumLength(80);
    }
}

public sealed class SetRolePermissionCommandHandler : IRequestHandler<SetRolePermissionCommand, PermissionCellDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IPermissionCatalog _catalog;
    private readonly IPermissionOverrideStore _store;
    private readonly ICurrentUserService _user;

    public SetRolePermissionCommandHandler(IHrmsDbContext db, IPermissionCatalog catalog, IPermissionOverrideStore store, ICurrentUserService user)
    {
        _db = db;
        _catalog = catalog;
        _store = store;
        _user = user;
    }

    public async Task<PermissionCellDto> Handle(SetRolePermissionCommand r, CancellationToken ct)
    {
        var hospitalId = PermissionHospital.Require(_user);
        if (!_catalog.Endpoints.ContainsKey(r.Permission))
            throw new InvalidOperationException(Tr.T("Unknown permission."));
        if (PermissionMatrix.IsProtected(r.Role, r.Permission))
            throw new InvalidOperationException(Tr.T("The hospital administrator always keeps access to administration."));

        // Rows are never removed, so going back to the default and changing it again reuses the same row.
        var row = await _db.RolePermissionOverrides.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.Role == r.Role && x.Permission == r.Permission, ct);
        var before = row is { IsDeleted: false } ? row.Granted : (bool?)null;
        if (r.Granted is bool granted)
        {
            if (row is null)
            {
                row = new RolePermissionOverride { HospitalId = hospitalId, Role = r.Role, Permission = r.Permission };
                _db.RolePermissionOverrides.Add(row);
            }
            row.Granted = granted;
            row.IsDeleted = false;
        }
        else if (row is not null)
        {
            row.IsDeleted = true;
        }

        if (before != r.Granted)
        {
            string State(bool? v) => v switch { true => Tr.T("allowed"), false => Tr.T("denied"), _ => Tr.T("default") };
            _db.AuditLogs.Add(new AuditLog
            {
                EntityType = "Permission", EntityId = 0, Action = "PermissionChanged", UserName = _user.UserName, UserIdInt = _user.UserId,
                Description = Tr.F("{0} – {1}: {2} → {3}", r.Role, r.Permission, State(before), State(r.Granted))
            });
        }
        await _db.SaveChangesAsync(ct);
        _store.Invalidate(hospitalId);

        var def = _catalog.DefaultFor(r.Role, r.Permission);
        return new PermissionCellDto(r.Role, def, r.Granted, r.Granted ?? def != DefaultAccess.None, false);
    }
}

/// <summary>Removes every override of the current hospital: back to the access written in code.</summary>
public sealed record ResetPermissionsCommand : IRequest<int>;

public sealed class ResetPermissionsCommandHandler : IRequestHandler<ResetPermissionsCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly IPermissionOverrideStore _store;
    private readonly ICurrentUserService _user;

    public ResetPermissionsCommandHandler(IHrmsDbContext db, IPermissionOverrideStore store, ICurrentUserService user)
    {
        _db = db;
        _store = store;
        _user = user;
    }

    public async Task<int> Handle(ResetPermissionsCommand r, CancellationToken ct)
    {
        var hospitalId = PermissionHospital.Require(_user);
        var rows = await _db.RolePermissionOverrides.Where(x => x.HospitalId == hospitalId).ToListAsync(ct);
        foreach (var row in rows) row.IsDeleted = true;
        if (rows.Count > 0)
            _db.AuditLogs.Add(new AuditLog
            {
                EntityType = "Permission", EntityId = 0, Action = "PermissionsReset", UserName = _user.UserName, UserIdInt = _user.UserId,
                Description = Tr.F("{0} permission changes removed; roles have the default access again.", rows.Count)
            });
        await _db.SaveChangesAsync(ct);
        _store.Invalidate(hospitalId);
        return rows.Count;
    }
}

/// <summary>For the menu and page guards: modules whose pages the administrator opened to, or closed for, the current user.</summary>
public sealed record MyPermissionsDto(IReadOnlyList<string> GrantedViews, IReadOnlyList<string> DeniedViews);

public sealed record GetMyPermissionsQuery : IRequest<MyPermissionsDto>;

public sealed class GetMyPermissionsQueryHandler : IRequestHandler<GetMyPermissionsQuery, MyPermissionsDto>
{
    private readonly IPermissionCatalog _catalog;
    private readonly IPermissionOverrideStore _store;
    private readonly ICurrentUserService _user;

    private readonly Organization.Hospitals.IHospitalModuleStore _modules;

    public GetMyPermissionsQueryHandler(IPermissionCatalog catalog, IPermissionOverrideStore store, ICurrentUserService user, Organization.Hospitals.IHospitalModuleStore modules)
    {
        _modules = modules;
        _catalog = catalog;
        _store = store;
        _user = user;
    }

    public async Task<MyPermissionsDto> Handle(GetMyPermissionsQuery r, CancellationToken ct)
    {
        if (_user.IsSuperAdmin || _user.HospitalId is not int hospitalId) return new MyPermissionsDto([], []);
        var overrides = await _store.GetAsync(hospitalId, ct);
        var roles = PermissionMatrix.Roles.Where(_user.IsInRole).ToList();
        if (_user.IsInRole("Laboratori") && !roles.Contains(SystemRoles.Laboratory)) roles.Add(SystemRoles.Laboratory);

        var off = await _modules.GetDisabledAsync(hospitalId, ct);
        var granted = new List<string>();
        var denied = new List<string>();
        foreach (var module in PermissionMatrix.Modules)
        {
            // Switched off for the whole hospital: nobody's role brings it back.
            if (off.Contains(module)) { denied.Add(module); continue; }
            var key = PermissionMatrix.Key(module, PermissionAction.View);
            var touched = roles.Where(role => !PermissionMatrix.IsProtected(role, key) && overrides.ContainsKey((role, key))).ToList();
            if (touched.Count == 0) continue;
            if (touched.Any(role => overrides[(role, key)])) { granted.Add(module); continue; }
            var anyByDefault = roles.Except(touched).Any(role => _catalog.DefaultFor(role, key) != DefaultAccess.None);
            if (!anyByDefault) denied.Add(module);
        }
        return new MyPermissionsDto(granted, denied);
    }
}
