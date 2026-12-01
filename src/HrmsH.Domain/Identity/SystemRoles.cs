namespace HrmsH.Domain.Identity;

public static class SystemRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string HospitalAdmin = "HospitalAdmin";
    public const string Reception = "Reception";
    public const string Doctor = "Doctor";
    public const string Nurse = "Nurse";
    public const string Pharmacist = "Pharmacist";
    public const string Finance = "Finance";
    public const string Manager = "Manager";
    public const string Laboratory = "Laboratory";

    /// <summary>Patient portal user (never a staff role: not part of <see cref="AnyStaff"/>).</summary>
    public const string Patient = "Patient";

    /// <summary>Comma-separated list of every staff role, for use in [Authorize(Roles = ...)].</summary>
    public const string AnyStaff =
        SuperAdmin + "," + HospitalAdmin + "," + Reception + "," + Doctor + "," + Nurse + "," +
        Pharmacist + "," + Finance + "," + Manager + "," + Laboratory;

    public static readonly IReadOnlyList<string> All = new[]
    {
        SuperAdmin,
        HospitalAdmin,
        Reception,
        Doctor,
        Nurse,
        Pharmacist,
        Finance,
        Manager,
        Laboratory,
        Patient
    };
}

