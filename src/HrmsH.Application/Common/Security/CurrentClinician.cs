using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Common.Security;

public sealed record ClinicianInfo(int StaffMemberId, int? DepartmentId);

/// <summary>
/// The "a doctor works with their own data" rule in one place (it used to be copied into every controller).
///
/// A user is <see cref="IsDoctorOnly"/> when they have the Doctor role and none of the roles that legitimately see
/// everyone's work (SuperAdmin, HospitalAdmin, Manager, Reception). Such a user is limited to their own
/// appointments, visits, patients and schedule. The rule fails closed: a doctor-only account without a staff record
/// gets <see cref="ForbiddenAccessException"/>, not everyone's data.
/// </summary>
public interface ICurrentClinician
{
    bool IsDoctorOnly { get; }

    /// <summary>The current user's staff record (any role), or null if the user has none.</summary>
    Task<ClinicianInfo?> GetAsync(CancellationToken ct = default);

    /// <summary>For doctor-only users: their staff record (or Forbidden if missing). For everyone else: null (no restriction).</summary>
    Task<ClinicianInfo?> ScopeAsync(CancellationToken ct = default);

    /// <summary>Throws Forbidden when a doctor-only user touches a record that belongs to another doctor.</summary>
    Task EnsureOwnsAsync(int? doctorStaffMemberId, string what, CancellationToken ct = default);
}

public sealed class CurrentClinician : ICurrentClinician
{
    private static readonly string[] SeeEveryone = [SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager, SystemRoles.Reception];

    private readonly ICurrentUserService _user;
    private readonly IHrmsDbContext _db;
    private ClinicianInfo? _cached;
    private bool _loaded;

    public CurrentClinician(ICurrentUserService user, IHrmsDbContext db)
    {
        _user = user;
        _db = db;
    }

    public bool IsDoctorOnly =>
        _user.IsInRole(SystemRoles.Doctor) && !_user.IsSuperAdmin && !SeeEveryone.Any(_user.IsInRole);

    public async Task<ClinicianInfo?> GetAsync(CancellationToken ct = default)
    {
        if (_loaded) return _cached;
        _loaded = true;
        if (_user.UserId is not int uid) return null;
        _cached = await _db.StaffMembers.AsNoTracking()
            .Where(s => s.UserId == uid)
            .Select(s => new ClinicianInfo(s.Id, s.DepartmentId))
            .FirstOrDefaultAsync(ct);
        return _cached;
    }

    public async Task<ClinicianInfo?> ScopeAsync(CancellationToken ct = default)
    {
        if (!IsDoctorOnly) return null;
        return await GetAsync(ct)
               ?? throw new ForbiddenAccessException("Your account is not linked to a staff profile. Ask an administrator to link it.");
    }

    public async Task EnsureOwnsAsync(int? doctorStaffMemberId, string what, CancellationToken ct = default)
    {
        var me = await ScopeAsync(ct);
        if (me is not null && doctorStaffMemberId != me.StaffMemberId)
            throw new ForbiddenAccessException($"This {what} belongs to another doctor.");
    }
}

/// <summary>A request about one doctor's own settings (profile, schedule, visit settings, slots).</summary>
public interface IDoctorOwnedRequest
{
    int StaffMemberId { get; }
}

/// <summary>Doctor-only users may read and change their own settings only; everyone else is governed by endpoint roles.</summary>
public sealed class DoctorOwnershipBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ICurrentClinician _clinician;

    public DoctorOwnershipBehavior(ICurrentClinician clinician) => _clinician = clinician;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is IDoctorOwnedRequest owned)
            await _clinician.EnsureOwnsAsync(owned.StaffMemberId, "doctor profile", cancellationToken);
        return await next(cancellationToken);
    }
}
