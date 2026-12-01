using Microsoft.AspNetCore.Identity;

namespace HrmsH.Infrastructure.Persistence;

public class ApplicationUser : IdentityUser<int>
{
    public int? HospitalId { get; set; }
    public int? FacilityId { get; set; }

    /// <summary>Set for patient-portal accounts: the patient this account belongs to.</summary>
    public int? PatientId { get; set; }
}

