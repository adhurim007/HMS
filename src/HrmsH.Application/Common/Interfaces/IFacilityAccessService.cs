namespace HrmsH.Application.Common.Interfaces;

public interface IFacilityAccessService
{
    /// <summary>True when the current user is allowed to work in the given facility.</summary>
    Task<bool> CanAccessFacilityAsync(int facilityId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Facility to use when the request names none: the user's primary facility for facility-bound users,
    /// null for hospital-wide users and super admins.
    /// </summary>
    Task<int?> GetDefaultFacilityIdAsync(CancellationToken cancellationToken = default);
}
