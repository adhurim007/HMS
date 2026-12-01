using HrmsH.Application.Billing.Documents;
using HrmsH.Domain.Identity;

namespace HrmsH.Application.Reports.Center;

public enum ReportValueKind { Text, Integer, Decimal, Money, Percent, Date }

/// <summary>How a report uses the date filter: a range, a single "as of" day, or none (a snapshot of now).</summary>
public enum ReportPeriodMode { Range, AsOf, None }

public sealed record ReportColumn(string Key, string Title, ReportValueKind Kind);

public sealed record ReportKpi(string Label, string Value, string? Hint = null);

/// <summary>Bar chart drawn from two columns of the table (first <see cref="MaxBars"/> rows).</summary>
public sealed record ReportChart(string Title, string LabelKey, string ValueKey, int MaxBars = 12);

public sealed record ReportGroupOption(string Key, string Label);

/// <summary>One printable/exportable report: KPIs, an optional chart and a table. Row keys match column keys.</summary>
public sealed class ReportResult
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public string? GroupBy { get; init; }
    public required IReadOnlyList<ReportColumn> Columns { get; init; }
    public required IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; init; }
    public IReadOnlyDictionary<string, object?>? Totals { get; init; }
    public IReadOnlyList<ReportKpi> Kpis { get; init; } = [];
    public ReportChart? Chart { get; init; }
    public DateTime GeneratedAt { get; init; }
    public string? GeneratedBy { get; init; }
    public string? Note { get; init; }

    /// <summary>Shown instead of an empty table.</summary>
    public string EmptyMessage { get; init; } = "No data for the selected period.";
}

public sealed record ReportDefinition(
    string Key,
    string Title,
    string Description,
    string Category,
    string Icon,
    ReportPeriodMode PeriodMode,
    IReadOnlyList<ReportGroupOption> GroupBy,
    IReadOnlyList<string> Roles);

/// <summary>Renders any <see cref="ReportResult"/> as a PDF or an Excel workbook (Infrastructure).</summary>
public interface IReportExporter
{
    byte[] ToPdf(ReportResult report, DocumentHeader header);
    byte[] ToXlsx(ReportResult report);
}

/// <summary>The report catalogue: what exists, who may run it, which filters it takes.</summary>
public static class ReportCatalog
{
    private static readonly string[] Admins = [SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager];
    private static string[] With(params string[] extra) => [.. Admins, .. extra];

    public static readonly IReadOnlyList<ReportDefinition> All =
    [
        new("revenue", "Revenue", "Billed amounts by day, by kind of service or by item (cancelled and draft invoices excluded).",
            "Finance", "ri-line-chart-line", ReportPeriodMode.Range,
            [new("day", "By day"), new("category", "By kind"), new("item", "By service / item")], With(SystemRoles.Finance)),
        new("collections", "Collections", "Money received, by payment method or by day, split between patients and insurers.",
            "Finance", "ri-money-euro-circle-line", ReportPeriodMode.Range,
            [new("method", "By method"), new("day", "By day")], With(SystemRoles.Finance)),
        new("receivables-aging", "Patient receivables (aging)", "What patients still owe on their share, by age of the invoice.",
            "Finance", "ri-time-line", ReportPeriodMode.AsOf, [], With(SystemRoles.Finance)),
        new("pharmacy-margin", "Pharmacy sales & margin", "Medicines sold with revenue, cost of goods (FEFO batches) and gross margin.",
            "Pharmacy", "ri-capsule-line", ReportPeriodMode.Range, [], With(SystemRoles.Finance, SystemRoles.Pharmacist)),
        new("stock-valuation", "Stock valuation", "Stock on hand at cost and at sale price, nearest expiry and expired quantity.",
            "Pharmacy", "ri-archive-line", ReportPeriodMode.None, [], With(SystemRoles.Finance, SystemRoles.Pharmacist)),
        new("morbidity-icd10", "Morbidity (ICD-10)", "Diagnoses of outpatient visits and inpatient discharges by sex and age group.",
            "Clinical", "ri-stethoscope-line", ReportPeriodMode.Range, [], With(SystemRoles.Doctor)),
        new("bed-occupancy", "Bed occupancy", "Occupancy rate, bed-days, admissions, discharges and average length of stay per ward.",
            "Clinical", "ri-hotel-bed-line", ReportPeriodMode.Range, [], With(SystemRoles.Doctor, SystemRoles.Nurse)),
        new("appointments", "Appointments & no-shows", "Booked, completed, cancelled and missed appointments per doctor.",
            "Operations", "ri-calendar-check-line", ReportPeriodMode.Range, [], With(SystemRoles.Reception)),
        new("lab-workload", "Laboratory workload", "Tests ordered, resulted and validated, with the average turnaround time.",
            "Operations", "ri-test-tube-line", ReportPeriodMode.Range, [], With(SystemRoles.Laboratory, "Laboratori")),
    ];

    public static ReportDefinition? Find(string key) =>
        All.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
}
