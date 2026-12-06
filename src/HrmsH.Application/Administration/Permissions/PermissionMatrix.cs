namespace HrmsH.Application.Administration.Permissions;

public enum PermissionAction { View, Create, Edit, Delete, Approve }

/// <summary>Access a role has by default (from the code) to all endpoints behind one permission.</summary>
public enum DefaultAccess { None, Partial, Full }

/// <summary>Modules, the controllers behind them and the roles the matrix shows.</summary>
public static class PermissionMatrix
{
    public static readonly IReadOnlyList<string> Roles =
        [Domain.Identity.SystemRoles.HospitalAdmin, Domain.Identity.SystemRoles.Manager, Domain.Identity.SystemRoles.Reception,
         Domain.Identity.SystemRoles.Doctor, Domain.Identity.SystemRoles.Nurse, Domain.Identity.SystemRoles.Laboratory,
         Domain.Identity.SystemRoles.Pharmacist, Domain.Identity.SystemRoles.Finance];

    /// <summary>Controller (without "Controller") → module. Controllers not listed (sign-in, profile, messages, portal, dashboard) are never controlled by the matrix.</summary>
    public static readonly IReadOnlyDictionary<string, string> ModuleOfController = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Patients"] = "patients", ["PatientDuplicates"] = "patients", ["PatientAllergies"] = "patients", ["PatientPhoto"] = "patients", ["PortalMessages"] = "patients", ["PortalFamily"] = "patients", ["VitalSigns"] = "patients",
        ["Appointments"] = "appointments",
        ["Queue"] = "queue", ["Triage"] = "queue",
        ["Visits"] = "visits", ["ClinicalDocuments"] = "visits", ["Prescriptions"] = "visits", ["Icd10"] = "visits", ["ClinicalFavorites"] = "visits",
        ["Laboratory"] = "laboratory", ["Diagnostics"] = "laboratory",
        ["Inpatient"] = "inpatient", ["NursingShift"] = "inpatient",
        ["Invoices"] = "billing", ["Payments"] = "billing", ["CreditNotes"] = "billing", ["Installments"] = "billing",
        ["CashRegister"] = "billing", ["Services"] = "billing", ["InvoiceDiscounts"] = "billing", ["Expenses"] = "billing", ["Fiscal"] = "billing",
        ["Insurance"] = "insurance",
        ["Products"] = "pharmacy", ["Stock"] = "pharmacy", ["StockTransfers"] = "pharmacy", ["StockWriteOffs"] = "pharmacy", ["PharmacyPurchases"] = "pharmacy", ["PharmacySales"] = "pharmacy",
        ["Procurement"] = "pharmacy",
        ["Reports"] = "reports", ["ReportCenter"] = "reports",
        ["Staff"] = "staff", ["StaffRoster"] = "staff", ["Doctors"] = "staff", ["DoctorRevenueRules"] = "staff", ["DoctorRevenueShares"] = "staff",
        ["Users"] = "administration", ["Roles"] = "administration", ["Menus"] = "administration", ["Departments"] = "administration",
        ["Facilities"] = "administration", ["HospitalSettings"] = "administration", ["Localization"] = "administration", ["Audit"] = "administration",
        ["Assets"] = "administration", ["NotificationTemplates"] = "administration",
    };

    public static readonly IReadOnlyList<string> Modules =
        ["patients", "appointments", "queue", "visits", "laboratory", "inpatient", "billing", "insurance", "pharmacy", "reports", "staff", "administration"];

    public static string Key(string module, PermissionAction action) => $"{module}.{action.ToString().ToLowerInvariant()}";

    /// <summary>GET reads, POST creates, PUT/PATCH edit, DELETE deletes; an endpoint may say otherwise with [Permission].</summary>
    public static PermissionAction ActionOf(string httpMethod) => httpMethod.ToUpperInvariant() switch
    {
        "GET" or "HEAD" => PermissionAction.View,
        "PUT" or "PATCH" => PermissionAction.Edit,
        "DELETE" => PermissionAction.Delete,
        _ => PermissionAction.Create,
    };

    /// <summary>"Laboratori" and other spellings used in the code count as the matrix role.</summary>
    public static string? Normalize(string role) =>
        Roles.FirstOrDefault(r => string.Equals(r, role, StringComparison.OrdinalIgnoreCase))
        ?? (role.Equals("Laboratori", StringComparison.OrdinalIgnoreCase) ? Domain.Identity.SystemRoles.Laboratory : null);

    /// <summary>The hospital administrator always keeps administration, so nobody can lock themselves out.</summary>
    public static bool IsProtected(string role, string permission) =>
        role == Domain.Identity.SystemRoles.HospitalAdmin && permission.StartsWith("administration.", StringComparison.Ordinal);

    /// <summary>
    /// Decision for one endpoint: allowed when any of the user's roles is allowed, where a role is allowed by its override,
    /// or, without one, by the roles written on the endpoint.
    /// </summary>
    public static bool Decide(IEnumerable<string> userRoles, IReadOnlyCollection<string> rolesAllowedInCode, IReadOnlyDictionary<(string Role, string Permission), bool> overrides, string permission)
    {
        foreach (var raw in userRoles)
        {
            var role = Normalize(raw);
            var inCode = rolesAllowedInCode.Any(r => string.Equals(r, raw, StringComparison.OrdinalIgnoreCase) || (role != null && Normalize(r) == role));
            if (role != null && !IsProtected(role, permission) && overrides.TryGetValue((role, permission), out var granted))
            {
                if (granted) return true;
                continue;
            }
            if (inCode) return true;
        }
        return false;
    }
}

/// <summary>Endpoints of the API grouped by permission, with the roles the code allows on each (built from the controllers).</summary>
public interface IPermissionCatalog
{
    /// <summary>Permission → for every endpoint behind it, the roles allowed in code (empty set = every staff role).</summary>
    IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>> Endpoints { get; }

    DefaultAccess DefaultFor(string role, string permission);
}

/// <summary>Overrides per hospital, cached; dropped from the cache when they change.</summary>
public interface IPermissionOverrideStore
{
    Task<IReadOnlyDictionary<(string Role, string Permission), bool>> GetAsync(int hospitalId, CancellationToken ct = default);
    void Invalidate(int hospitalId);
}
