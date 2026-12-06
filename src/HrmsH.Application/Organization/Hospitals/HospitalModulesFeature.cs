using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Administration.Permissions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Menus.Dtos;
using HrmsH.Application.Staff.Doctors;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Organization;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Organization.Hospitals;

// ───────────────────────────── active modules ─────────────────────────────

/// <summary>
/// Modules a hospital may work without. A module that is off disappears from the menu and its pages, and the API refuses
/// changes in it; reading stays possible, so the history already in patients' records is not lost from view.
/// The other modules (patients, visits, billing, staff, reports, administration) are always on.
/// </summary>
public static class HospitalModules
{
    public static readonly IReadOnlyList<string> Optional = ["appointments", "queue", "laboratory", "inpatient", "insurance", "pharmacy"];

    private static readonly (string Prefix, string Module)[] Paths =
    [
        ("appointments", "appointments"), ("queue", "queue"), ("diagnostics", "laboratory"),
        ("inpatient", "inpatient"), ("insurance", "insurance"), ("pharmacy", "pharmacy")
    ];

    public static IReadOnlySet<string> Parse(string? disabled) =>
        (disabled ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Optional.Contains).ToHashSet();

    /// <summary>What is stored: the optional modules that are not in the list of active ones.</summary>
    public static string? DisabledFrom(IEnumerable<string> active)
    {
        var off = Optional.Except(active).ToList();
        return off.Count == 0 ? null : string.Join(',', off);
    }

    /// <summary>Module whose changes an endpoint makes, or null when no module switch applies to it.</summary>
    public static string? ModuleOfChange(string controller, string action, string httpMethod)
    {
        if (PermissionMatrix.ActionOf(httpMethod) == PermissionAction.View) return null;
        if (controller.Equals("Portal", StringComparison.OrdinalIgnoreCase))
            return action.Equals("Book", StringComparison.OrdinalIgnoreCase) ? "appointments" : null;
        return PermissionMatrix.ModuleOfController.TryGetValue(controller, out var module) && Optional.Contains(module) ? module : null;
    }

    /// <summary>Drops the menus of modules that are off, and groups left without any item.</summary>
    public static IReadOnlyList<MenuDto> FilterMenus(IReadOnlyList<MenuDto> menus, IReadOnlySet<string> disabled)
    {
        if (disabled.Count == 0) return menus;
        bool Off(MenuDto m)
        {
            var url = (m.Url ?? "").TrimStart('/');
            return Paths.Any(p => disabled.Contains(p.Module) && (url == p.Prefix || url.StartsWith(p.Prefix + "/", StringComparison.Ordinal)));
        }
        var kept = menus.Where(m => !Off(m)).ToList();
        return kept.Where(m => !string.IsNullOrEmpty(m.Url) || menus.All(c => c.ParentId != m.Id) || kept.Any(c => c.ParentId == m.Id)).ToList();
    }
}

/// <summary>Modules switched off per hospital, cached; dropped from the cache when they change.</summary>
public interface IHospitalModuleStore
{
    Task<IReadOnlySet<string>> GetDisabledAsync(int hospitalId, CancellationToken ct = default);
    void Invalidate(int hospitalId);
}

public sealed record HospitalModuleDto(string Module, bool Active);

public sealed record GetHospitalModulesQuery(int HospitalId) : IRequest<IReadOnlyList<HospitalModuleDto>>;

public sealed class GetHospitalModulesQueryHandler : IRequestHandler<GetHospitalModulesQuery, IReadOnlyList<HospitalModuleDto>>
{
    private readonly IHrmsDbContext _db;
    public GetHospitalModulesQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<HospitalModuleDto>> Handle(GetHospitalModulesQuery r, CancellationToken ct)
    {
        var row = await _db.Hospitals.AsNoTracking().Where(h => h.Id == r.HospitalId).Select(h => new { h.DisabledModules }).FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException(Tr.T("Hospital not found."));
        var off = HospitalModules.Parse(row.DisabledModules);
        return HospitalModules.Optional.Select(m => new HospitalModuleDto(m, !off.Contains(m))).ToList();
    }
}

public sealed record SetHospitalModulesCommand(int HospitalId, IReadOnlyList<string> ActiveModules) : IRequest<IReadOnlyList<HospitalModuleDto>>;

public sealed class SetHospitalModulesCommandValidator : AbstractValidator<SetHospitalModulesCommand>
{
    public SetHospitalModulesCommandValidator()
    {
        RuleFor(x => x.ActiveModules).NotNull();
        RuleForEach(x => x.ActiveModules).Must(m => HospitalModules.Optional.Contains(m)).WithMessage("Unknown module.");
    }
}

public sealed class SetHospitalModulesCommandHandler : IRequestHandler<SetHospitalModulesCommand, IReadOnlyList<HospitalModuleDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IHospitalModuleStore _store;
    public SetHospitalModulesCommandHandler(IHrmsDbContext db, ICurrentUserService user, IHospitalModuleStore store) { _db = db; _user = user; _store = store; }

    public async Task<IReadOnlyList<HospitalModuleDto>> Handle(SetHospitalModulesCommand r, CancellationToken ct)
    {
        if (!_user.IsSuperAdmin) throw new ForbiddenAccessException(Tr.T("Only the super administrator manages hospitals."));
        var h = await _db.Hospitals.FirstOrDefaultAsync(x => x.Id == r.HospitalId, ct) ?? throw new NotFoundException(Tr.T("Hospital not found."));
        var before = h.DisabledModules;
        h.DisabledModules = HospitalModules.DisabledFrom(r.ActiveModules);
        if (before != h.DisabledModules)
            _db.AuditLogs.Add(new AuditLog
            {
                EntityType = "Hospital", EntityId = h.Id, Action = "ModulesChanged", UserName = _user.UserName, UserIdInt = _user.UserId,
                Description = Tr.F("Modules switched off: {0} → {1}", before ?? "–", h.DisabledModules ?? "–")
            });
        await _db.SaveChangesAsync(ct);
        _store.Invalidate(h.Id);
        var off = HospitalModules.Parse(h.DisabledModules);
        return HospitalModules.Optional.Select(m => new HospitalModuleDto(m, !off.Contains(m))).ToList();
    }
}

// ───────────────────────────── new hospital wizard ─────────────────────────────

/// <summary>Hospital, first facility (with departments), administrator account, branding and modules in one transaction.</summary>
public sealed record RegisterHospitalCommand : IRequest<RegisteredHospitalDto>
{
    public string Name { get; init; } = "";
    public string? Code { get; init; }
    public string? LegalName { get; init; }
    public string? TaxNumber { get; init; }
    public string? BusinessNumber { get; init; }
    public string? Address { get; init; }
    public string? City { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? BrandColor { get; init; }
    public string? DocumentFooter { get; init; }
    public string FacilityName { get; init; } = "";
    public string? FacilityAddress { get; init; }
    public IReadOnlyList<string> Departments { get; init; } = [];
    public string AdminEmail { get; init; } = "";
    public string AdminPassword { get; init; } = "";
    public IReadOnlyList<string> ActiveModules { get; init; } = [];
}

public sealed record RegisteredHospitalDto(int HospitalId, int FacilityId, string AdminEmail);

public sealed class RegisterHospitalCommandValidator : AbstractValidator<RegisterHospitalCommand>
{
    public RegisterHospitalCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.").MaximumLength(200);
        RuleFor(x => x.Code).MaximumLength(50);
        RuleFor(x => x.LegalName).MaximumLength(200);
        RuleFor(x => x.TaxNumber).MaximumLength(50).Matches(@"^[0-9A-Za-z\- ]*$").WithMessage("The fiscal number may contain only letters, digits and dashes.");
        RuleFor(x => x.BusinessNumber).MaximumLength(50).Matches(@"^[0-9A-Za-z\- ]*$").WithMessage("The business number may contain only letters, digits and dashes.");
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(50).Matches(@"^[0-9+()\- /]*$").WithMessage("Enter a valid phone number.");
        RuleFor(x => x.Email).MaximumLength(200).EmailAddress().WithMessage("Enter a valid email address.").When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.BrandColor).Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Choose a colour in the form #RRGGBB.").When(x => !string.IsNullOrWhiteSpace(x.BrandColor));
        RuleFor(x => x.DocumentFooter).MaximumLength(500);
        RuleFor(x => x.FacilityName).NotEmpty().WithMessage("Write the name of the first facility.").MaximumLength(200);
        RuleFor(x => x.FacilityAddress).MaximumLength(500);
        RuleFor(x => x.Departments).NotNull().Must(d => d is null || d.Count <= 50).WithMessage("At most 50 departments.");
        RuleForEach(x => x.Departments).MaximumLength(200);
        RuleFor(x => x.AdminEmail).NotEmpty().EmailAddress().WithMessage("Enter a valid email address.").MaximumLength(256);
        RuleFor(x => x.AdminPassword).NotEmpty().MinimumLength(8).WithMessage("The password must have at least 8 characters.");
        RuleFor(x => x.ActiveModules).NotNull();
        RuleForEach(x => x.ActiveModules).Must(m => HospitalModules.Optional.Contains(m)).WithMessage("Unknown module.");
    }
}

public sealed class RegisterHospitalCommandHandler : IRequestHandler<RegisterHospitalCommand, RegisteredHospitalDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IUserAccountService _accounts;
    public RegisterHospitalCommandHandler(IHrmsDbContext db, ICurrentUserService user, IUserAccountService accounts) { _db = db; _user = user; _accounts = accounts; }

    public async Task<RegisteredHospitalDto> Handle(RegisterHospitalCommand r, CancellationToken ct)
    {
        if (!_user.IsSuperAdmin) throw new ForbiddenAccessException(Tr.T("Only the super administrator manages hospitals."));
        var code = Clean(r.Code)?.ToUpperInvariant();
        // The database keeps codes unique among deleted hospitals too.
        if (code is not null && await _db.Hospitals.IgnoreQueryFilters().AnyAsync(h => h.Code == code, ct))
            throw new InvalidOperationException(Tr.T("Hospital code already exists."));
        var email = r.AdminEmail.Trim();
        if (await _accounts.EmailExistsAsync(email, ct))
            throw new InvalidOperationException(Tr.T("A user with this email already exists."));

        var hospital = new Hospital
        {
            Name = r.Name.Trim(), Code = code, LegalName = Clean(r.LegalName), TaxNumber = Clean(r.TaxNumber), BusinessNumber = Clean(r.BusinessNumber),
            Address = Clean(r.Address), City = Clean(r.City), Phone = Clean(r.Phone), Email = Clean(r.Email),
            BrandColor = Clean(r.BrandColor)?.ToUpperInvariant(), DocumentFooter = Clean(r.DocumentFooter),
            DisabledModules = HospitalModules.DisabledFrom(r.ActiveModules)
        };
        var facility = new Facility { Hospital = hospital, Name = r.FacilityName.Trim(), Address = Clean(r.FacilityAddress) ?? Clean(r.Address) };
        foreach (var name in r.Departments.Select(d => (d ?? "").Trim()).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            facility.Departments.Add(new Department { Name = name });
        _db.Hospitals.Add(hospital);
        _db.Facilities.Add(facility);
        await _db.SaveChangesAsync(ct);
        // Same shape as the codes of facilities made elsewhere; the id keeps it unique.
        facility.Code = $"H{hospital.Id}-MAIN";

        await _accounts.CreateAsync(email, r.AdminPassword, hospital.Id, SystemRoles.HospitalAdmin, ct);
        _db.AuditLogs.Add(new AuditLog
        {
            EntityType = "Hospital", EntityId = hospital.Id, Action = "HospitalRegistered", UserName = _user.UserName, UserIdInt = _user.UserId,
            Description = Tr.F("Hospital {0} registered; administrator {1}", hospital.Name, email)
        });
        await _db.SaveChangesAsync(ct);
        return new RegisteredHospitalDto(hospital.Id, facility.Id, email);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
