using HrmsH.Domain.Common;

namespace HrmsH.Domain.Identity;

/// <summary>
/// An administrator's change to what a role may do in one hospital: allow or deny one permission ("billing.create").
/// Without a row the role keeps the access written in code.
/// </summary>
public class RolePermissionOverride : BaseEntity
{
    public int HospitalId { get; set; }
    public string Role { get; set; } = default!;
    public string Permission { get; set; } = default!;
    public bool Granted { get; set; }
}
