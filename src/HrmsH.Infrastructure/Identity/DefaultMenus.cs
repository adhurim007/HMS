using HrmsH.Domain.Identity;

namespace HrmsH.Infrastructure.Identity;

/// <summary>One sidebar entry and the roles that get it on a new installation.</summary>
public sealed record DefaultMenu(string Key, string Name, string? Url, string Icon, int Order, IReadOnlyList<string> Roles, string? Parent = null);

/// <summary>
/// The sidebar, per role. A role is listed only where the page's API lets it work; administrators change the result in "Menus".
/// Parents come before their children.
/// </summary>
public static class DefaultMenus
{
    private const string SA = SystemRoles.SuperAdmin, HA = SystemRoles.HospitalAdmin, M = SystemRoles.Manager, Rec = SystemRoles.Reception,
        Doc = SystemRoles.Doctor, Nur = SystemRoles.Nurse, Lab = SystemRoles.Laboratory, Pha = SystemRoles.Pharmacist, Fin = SystemRoles.Finance;

    private static string[] Admins(params string[] more) => [SA, HA, M, .. more];
    private static readonly string[] Staff = Admins(Rec, Doc, Nur, Lab, Pha, Fin);

    public static readonly IReadOnlyList<DefaultMenu> All =
    [
        new("menu.dashboard", "Dashboard", "/dashboard", "ri-dashboard-2-line", 1, Staff),
        new("menu.myDay", "My day", "/my-day", "ri-sun-line", 1, [Doc]),
        new("menu.patients", "Patients", "/patients", "ri-user-3-line", 2, Staff),
        new("menu.appointments", "Appointments", "/appointments", "ri-calendar-check-line", 3, Admins(Rec, Doc, Nur)),
        new("menu.queue", "Queue", "/queue", "ri-team-line", 3, Admins(Rec, Nur, Doc, Lab)),
        new("menu.visits", "Visits", "/visits", "ri-hospital-line", 4, Admins(Rec, Doc, Nur)),
        new("menu.prescriptions", "Prescriptions", "/prescriptions", "ri-capsule-line", 4, Admins(Doc, Rec, Pha, Nur)),
        new("menu.clinicalTemplates", "Clinical templates", "/visits/templates", "ri-file-list-3-line", 4, Admins(Doc)),
        new("menu.inpatient", "Inpatient", "/inpatient", "ri-hotel-bed-line", 4, Admins(Rec, Nur, Doc)),
        new("menu.nursingShift", "Nursing shift", "/inpatient/shift", "ri-nurse-line", 4, Admins(Nur, Doc)),
        new("menu.doctors", "Doctors", "/doctors", "ri-user-star-line", 5, Admins(Rec, Doc)),

        new("menu.laboratory", "Laboratory", null, "ri-test-tube-line", 5, Admins(Lab, Doc, Nur, Rec)),
        new("menu.laboratory.workflow", "Laboratory work", "/diagnostics/laboratory-workflow", "ri-flask-line", 1, Admins(Lab, Nur, Rec), "menu.laboratory"),
        new("menu.laboratory.orders", "Laboratory orders", "/diagnostics/laboratory-orders", "ri-file-list-3-line", 2, Admins(Lab, Doc, Nur, Rec), "menu.laboratory"),
        new("menu.laboratory.samples", "Sample reception", "/diagnostics/sample-reception", "ri-barcode-line", 3, [SA, HA, Lab], "menu.laboratory"),
        new("menu.laboratory.critical", "Critical values", "/diagnostics/critical-values", "ri-alarm-warning-line", 4, Admins(Lab, Doc), "menu.laboratory"),
        new("menu.laboratory.catalog", "Test catalogue", "/diagnostics/test-catalog", "ri-book-2-line", 5, Admins(Lab), "menu.laboratory"),

        new("menu.billing", "Billing", "/billing", "ri-file-list-3-line", 6, Admins(Rec, Fin)),
        new("menu.installments", "Installments", "/installments", "ri-calendar-todo-line", 6, Admins(Rec, Fin)),
        new("menu.cashRegister", "Cash register", "/cash-register", "ri-safe-2-line", 7, Admins(Fin, Rec, Pha, Lab)),

        new("menu.pharmacy", "Pharmacy", null, "ri-medicine-bottle-line", 7, Admins(Pha, Fin)),
        new("menu.pharmacy.sales", "Pharmacy sales", "/pharmacy/sales", "ri-shopping-cart-2-line", 0, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.pharmacy.products", "Pharmacy Products", "/pharmacy/products", "ri-medicine-bottle-line", 1, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.pharmacy.stock", "Stock", "/pharmacy/stock", "ri-box-3-line", 2, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.pharmacy.stockByFacility", "Stock by facility", "/pharmacy/stock-by-facility", "ri-building-line", 3, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.pharmacy.purchases", "Purchases", "/pharmacy/purchases", "ri-inbox-archive-line", 4, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.purchaseOrders", "Purchase orders", "/pharmacy/orders", "ri-truck-line", 5, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.pharmacy.transfers", "Stock transfers", "/pharmacy/transfers", "ri-arrow-left-right-line", 6, Admins(Pha, Fin), "menu.pharmacy"),
        new("menu.pharmacy.writeOffs", "Returns and write-offs", "/pharmacy/write-offs", "ri-delete-bin-6-line", 7, Admins(Pha, Fin), "menu.pharmacy"),

        new("menu.insurance", "Insurance", "/insurance", "ri-shield-cross-line", 8, Admins(Fin, Rec)),
        new("menu.finance", "Finance", null, "ri-funds-line", 8, Admins(Fin)),
        new("menu.finance.expenses", "Expenses", "/billing/expenses", "ri-wallet-3-line", 1, Admins(Fin), "menu.finance"),
        new("menu.finance.dailyClose", "Daily close", "/billing/daily-close", "ri-calendar-check-line", 2, Admins(Fin), "menu.finance"),
        new("menu.finance.discounts", "Discount approvals", "/billing/discounts", "ri-percent-line", 3, Admins(), "menu.finance"),
        new("menu.finance.doctorRevenue", "Doctors' revenue", "/reports/doctor-revenue", "ri-funds-line", 4, Admins(Fin), "menu.finance"),
        new("menu.finance.doctorRules", "Doctors' share rules", "/admin/doctor-revenue-rules", "ri-percent-line", 5, Admins(Fin), "menu.finance"),
        new("menu.finance.prices", "Service prices", "/admin/service-catalog", "ri-price-tag-3-line", 6, Admins(Fin), "menu.finance"),
        new("menu.myRevenue", "My revenue", "/reports/doctor-revenue", "ri-wallet-3-line", 9, [Doc]),
        new("menu.fiscal", "Fiscal receipts", "/billing/fiscal", "ri-receipt-line", 9, Admins(Fin, Rec)),
        // Every role that can run at least one report (the page lists only those it may run).
        new("menu.reports", "Reports", "/reports", "ri-bar-chart-box-line", 9, Staff),
        new("menu.staffRoster", "Staff roster", "/staff/roster", "ri-calendar-schedule-line", 9, Staff),
        new("menu.assets", "Rooms and equipment", "/admin/assets", "ri-tools-line", 10, Admins()),
        new("menu.portalMessages", "Patient messages", "/portal-messages", "ri-chat-3-line", 26, Admins(Rec, Doc, Nur)),

        new("menu.admin", "Administration", null, "ri-settings-3-line", 100, Admins()),
        new("menu.hospitals", "Hospitals", "/admin/hospitals", "ri-hospital-line", 0, [SA], "menu.admin"),
        new("menu.hospitalSettings", "Hospital settings", "/admin/hospital-settings", "ri-hospital-line", 0, Admins(), "menu.admin"),
        new("menu.facilities", "Facilities", "/admin/facilities", "ri-building-line", 1, Admins(), "menu.admin"),
        new("menu.notificationTemplates", "Notification templates", "/admin/notification-templates", "ri-mail-settings-line", 1, Admins(), "menu.admin"),
        new("menu.departments", "Departments", "/admin/departments", "ri-apps-2-line", 2, Admins(), "menu.admin"),
        new("menu.accountSecurity", "Account security", "/admin/security", "ri-shield-keyhole-line", 2, Admins(), "menu.admin"),
        new("menu.servicesConfig", "Services of departments and doctors", "/admin/services-config", "ri-service-line", 3, Admins(), "menu.admin"),
        new("menu.menus", "Menu Management", "/admin/menus", "ri-settings-3-line", 3, Admins(), "menu.admin"),
        new("menu.staff", "Staff", "/admin/staff", "ri-group-line", 4, Admins(), "menu.admin"),
        new("menu.users", "Users", "/admin/users", "ri-team-line", 4, Admins(), "menu.admin"),
        new("menu.permissions", "Role permissions", "/admin/permissions", "ri-lock-2-line", 5, [SA, HA], "menu.admin"),
        new("menu.localization", "Localization", "/admin/localization", "ri-translate-2", 5, Admins(), "menu.admin"),
        new("menu.audit", "Audit log", "/admin/audit", "ri-shield-check-line", 6, Admins(), "menu.admin"),
    ];

    /// <summary>The first menus, which older installations gave to every role (patients included).</summary>
    public static readonly IReadOnlySet<string> OnceForEveryRole = new HashSet<string>
    {
        "menu.dashboard", "menu.patients", "menu.appointments", "menu.visits", "menu.doctors", "menu.billing", "menu.pharmacy", "menu.pharmacy.products",
        "menu.pharmacy.stock", "menu.admin", "menu.facilities", "menu.departments", "menu.menus", "menu.users", "menu.localization"
    };
}
