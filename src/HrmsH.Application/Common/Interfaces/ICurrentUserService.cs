namespace HrmsH.Application.Common.Interfaces;

public interface ICurrentUserService
{
    int? UserId { get; }
    string? UserName { get; }
    int? HospitalId { get; }

    /// <summary>For patient-portal users: their own patient id (from the token, never from a request).</summary>
    int? PatientId { get; }
    bool IsSuperAdmin { get; }
    bool IsHospitalAdmin { get; }
    bool IsInRole(string role);
}

