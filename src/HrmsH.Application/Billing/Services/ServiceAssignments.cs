using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Dtos;
using HrmsH.Application.Billing.Services.Queries;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Services;

/// <summary>
/// Which catalogue services a department or a doctor may record on a visit.
/// Departments and staff are not covered by the global hospital filter, so every handler checks the hospital
/// explicitly: a hospital admin cannot read or rewrite another hospital's assignments by guessing ids.
/// </summary>
internal static class ServiceScope
{
    public static async Task EnsureDepartmentAsync(IHrmsDbContext db, ICurrentUserService user, int departmentId, CancellationToken ct)
    {
        var ok = await db.Departments.AsNoTracking().AnyAsync(d => d.Id == departmentId &&
            (user.IsSuperAdmin || db.Facilities.Any(f => f.Id == d.FacilityId && f.HospitalId == user.HospitalId)), ct);
        if (!ok) throw new NotFoundException("Department not found.");
    }

    /// <summary>Staff with facility assignments must have one in the user's hospital (unassigned legacy staff stay editable).</summary>
    public static async Task EnsureStaffAsync(IHrmsDbContext db, ICurrentUserService user, int staffMemberId, CancellationToken ct)
    {
        var ok = await db.StaffMembers.AsNoTracking().AnyAsync(s => s.Id == staffMemberId &&
            (user.IsSuperAdmin ||
             !db.StaffFacilityAssignments.Any(a => a.StaffMemberId == s.Id) ||
             db.StaffFacilityAssignments.Any(a => a.StaffMemberId == s.Id &&
                 db.Facilities.Any(f => f.Id == a.FacilityId && f.HospitalId == user.HospitalId))), ct);
        if (!ok) throw new NotFoundException("Staff member not found.");
    }

    public static async Task<HashSet<int>> ValidServiceIdsAsync(IHrmsDbContext db, IReadOnlyList<int>? ids, CancellationToken ct)
    {
        var wanted = (ids ?? []).Where(i => i > 0).ToHashSet();
        var existing = await db.ServiceItems.AsNoTracking().Where(s => wanted.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct);
        var unknown = wanted.Except(existing).ToList();
        if (unknown.Count > 0) throw new InvalidOperationException($"Unknown service id(s): {string.Join(", ", unknown)}.");
        return wanted;
    }
}

public sealed record GetDepartmentServicesQuery(int DepartmentId) : IRequest<IReadOnlyList<int>>;

public sealed class GetDepartmentServicesQueryHandler : IRequestHandler<GetDepartmentServicesQuery, IReadOnlyList<int>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetDepartmentServicesQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<int>> Handle(GetDepartmentServicesQuery r, CancellationToken ct)
    {
        await ServiceScope.EnsureDepartmentAsync(_db, _user, r.DepartmentId, ct);
        return await _db.DepartmentServices.AsNoTracking().Where(x => x.DepartmentId == r.DepartmentId).Select(x => x.ServiceItemId).ToListAsync(ct);
    }
}

public sealed record SetDepartmentServicesCommand(int DepartmentId, IReadOnlyList<int>? ServiceItemIds) : IRequest<Unit>;

public sealed class SetDepartmentServicesCommandHandler : IRequestHandler<SetDepartmentServicesCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public SetDepartmentServicesCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<Unit> Handle(SetDepartmentServicesCommand r, CancellationToken ct)
    {
        await ServiceScope.EnsureDepartmentAsync(_db, _user, r.DepartmentId, ct);
        var wanted = await ServiceScope.ValidServiceIdsAsync(_db, r.ServiceItemIds, ct);

        // Diff instead of delete-all/insert-all: unchanged rows keep their ids and audit history.
        var existing = await _db.DepartmentServices.Where(x => x.DepartmentId == r.DepartmentId).ToListAsync(ct);
        _db.DepartmentServices.RemoveRange(existing.Where(x => !wanted.Contains(x.ServiceItemId)));
        foreach (var id in wanted.Except(existing.Select(x => x.ServiceItemId)))
            _db.DepartmentServices.Add(new DepartmentService { DepartmentId = r.DepartmentId, ServiceItemId = id });
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record GetDoctorServicesQuery(int StaffMemberId) : IRequest<IReadOnlyList<int>>;

public sealed class GetDoctorServicesQueryHandler : IRequestHandler<GetDoctorServicesQuery, IReadOnlyList<int>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetDoctorServicesQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<int>> Handle(GetDoctorServicesQuery r, CancellationToken ct)
    {
        await ServiceScope.EnsureStaffAsync(_db, _user, r.StaffMemberId, ct);
        return await _db.DoctorServices.AsNoTracking().Where(x => x.StaffMemberId == r.StaffMemberId).Select(x => x.ServiceItemId).ToListAsync(ct);
    }
}

public sealed record SetDoctorServicesCommand(int StaffMemberId, IReadOnlyList<int>? ServiceItemIds) : IRequest<Unit>;

public sealed class SetDoctorServicesCommandHandler : IRequestHandler<SetDoctorServicesCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public SetDoctorServicesCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<Unit> Handle(SetDoctorServicesCommand r, CancellationToken ct)
    {
        await ServiceScope.EnsureStaffAsync(_db, _user, r.StaffMemberId, ct);
        var wanted = await ServiceScope.ValidServiceIdsAsync(_db, r.ServiceItemIds, ct);

        var existing = await _db.DoctorServices.Where(x => x.StaffMemberId == r.StaffMemberId).ToListAsync(ct);
        _db.DoctorServices.RemoveRange(existing.Where(x => !wanted.Contains(x.ServiceItemId)));
        foreach (var id in wanted.Except(existing.Select(x => x.ServiceItemId)))
            _db.DoctorServices.Add(new DoctorService { StaffMemberId = r.StaffMemberId, ServiceItemId = id });
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

/// <summary>Services the signed-in doctor may record: their own list plus their department's.</summary>
public sealed record GetMyServicesQuery : IRequest<IReadOnlyList<ServiceItemListDto>>;

public sealed class GetMyServicesQueryHandler : IRequestHandler<GetMyServicesQuery, IReadOnlyList<ServiceItemListDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    public GetMyServicesQueryHandler(IHrmsDbContext db, ICurrentClinician clinician) { _db = db; _clinician = clinician; }

    public async Task<IReadOnlyList<ServiceItemListDto>> Handle(GetMyServicesQuery request, CancellationToken ct)
    {
        if (await _clinician.GetAsync(ct) is not { } me) return [];
        return await _db.ServiceItems.AsNoTracking()
            .Where(x => x.IsActive &&
                        (_db.DoctorServices.Any(d => d.StaffMemberId == me.StaffMemberId && d.ServiceItemId == x.Id) ||
                         (me.DepartmentId != null && _db.DepartmentServices.Any(d => d.DepartmentId == me.DepartmentId && d.ServiceItemId == x.Id))))
            .OrderBy(x => x.Name)
            .Select(x => new ServiceItemListDto { Id = x.Id, Code = x.Code, Name = x.Name, Price = x.Price, IsActive = x.IsActive, DurationMinutes = x.DurationMinutes })
            .ToListAsync(ct);
    }
}
