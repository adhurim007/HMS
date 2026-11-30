using System.Security.Claims;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Api.Services;

/// <summary>
/// Decides which facilities the current user may work in.
/// - SuperAdmin: every facility.
/// - Facility-bound users (facility_id claim and/or StaffFacilityAssignments): only those facilities.
/// - HospitalAdmin, and users with no facility binding: every facility of their hospital.
/// Results are cached for the lifetime of the request (scoped service).
/// </summary>
public sealed class FacilityAccessService : IFacilityAccessService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IHrmsDbContext _db;

    private List<int>? _assignedFacilities;
    private readonly Dictionary<int, bool> _decisions = new();

    public FacilityAccessService(IHttpContextAccessor httpContextAccessor, IHrmsDbContext db)
    {
        _httpContextAccessor = httpContextAccessor;
        _db = db;
    }

    private ClaimsPrincipal? User => _httpContextAccessor.HttpContext?.User;

    public async Task<bool> CanAccessFacilityAsync(int facilityId, CancellationToken cancellationToken = default)
    {
        var user = User;
        if (user?.Identity?.IsAuthenticated != true)
            return false;

        if (user.IsInRole(SystemRoles.SuperAdmin))
            return true;

        if (_decisions.TryGetValue(facilityId, out var cached))
            return cached;

        var assigned = await GetAssignedFacilitiesAsync(cancellationToken);
        bool allowed;
        if (assigned.Contains(facilityId))
        {
            allowed = true;
        }
        else if (IsHospitalWide(user, assigned) && ReadIntClaim(user, "hospital_id") is int hospitalId)
        {
            allowed = await _db.Facilities
                .AsNoTracking()
                .AnyAsync(f => f.Id == facilityId && f.HospitalId == hospitalId, cancellationToken);
        }
        else
        {
            allowed = false;
        }

        _decisions[facilityId] = allowed;
        return allowed;
    }

    public async Task<int?> GetDefaultFacilityIdAsync(CancellationToken cancellationToken = default)
    {
        var user = User;
        if (user?.Identity?.IsAuthenticated != true || user.IsInRole(SystemRoles.SuperAdmin))
            return null;

        var assigned = await GetAssignedFacilitiesAsync(cancellationToken);
        return IsHospitalWide(user, assigned) ? null : assigned[0];
    }

    private static bool IsHospitalWide(ClaimsPrincipal user, List<int> assigned) =>
        user.IsInRole(SystemRoles.HospitalAdmin) || assigned.Count == 0;

    private async Task<List<int>> GetAssignedFacilitiesAsync(CancellationToken cancellationToken)
    {
        if (_assignedFacilities is not null)
            return _assignedFacilities;

        var user = User!;
        var result = new List<int>();

        if (ReadIntClaim(user, "facility_id") is int ownFacility)
            result.Add(ownFacility);

        if (ReadIntClaim(user, ClaimTypes.NameIdentifier) is int userId)
        {
            var today = DateTime.UtcNow.Date;
            var assignments = await _db.StaffFacilityAssignments
                .AsNoTracking()
                .Where(a => a.StaffMember.UserId == userId)
                .Where(a => a.FromDate == null || a.FromDate <= today)
                .Where(a => a.ToDate == null || a.ToDate >= today)
                .OrderByDescending(a => a.IsPrimary)
                .Select(a => a.FacilityId)
                .ToListAsync(cancellationToken);
            result.AddRange(assignments);
        }

        _assignedFacilities = result.Distinct().ToList();
        return _assignedFacilities;
    }

    private static int? ReadIntClaim(ClaimsPrincipal user, string type) =>
        int.TryParse(user.FindFirstValue(type), out var value) ? value : null;
}
