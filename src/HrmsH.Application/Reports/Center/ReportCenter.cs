using System.Globalization;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Reports.Center;

// ───────────────────────────── queries ─────────────────────────────

/// <summary>Reports the current user may run.</summary>
public sealed record GetReportCatalogQuery : IRequest<IReadOnlyList<ReportDefinition>>;

public sealed class GetReportCatalogQueryHandler : IRequestHandler<GetReportCatalogQuery, IReadOnlyList<ReportDefinition>>
{
    private readonly ICurrentUserService _user;
    public GetReportCatalogQueryHandler(ICurrentUserService user) => _user = user;

    public Task<IReadOnlyList<ReportDefinition>> Handle(GetReportCatalogQuery request, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ReportDefinition>>(ReportCatalog.All.Where(r => ReportAccess.CanRun(_user, r)).ToList());
}

/// <param name="From">First local day (inclusive). Defaults to the first day of the current month.</param>
/// <param name="To">Last local day (inclusive). Defaults to today.</param>
public sealed record RunReportQuery(string Key, DateOnly? From, DateOnly? To, string? GroupBy) : IRequest<ReportResult>;

public sealed record ExportReportQuery(string Key, DateOnly? From, DateOnly? To, string? GroupBy, string Format) : IRequest<PdfDocumentResult>;

internal static class ReportAccess
{
    public static bool CanRun(ICurrentUserService user, ReportDefinition r) => user.IsSuperAdmin || r.Roles.Any(user.IsInRole);
}

public sealed class RunReportQueryHandler : IRequestHandler<RunReportQuery, ReportResult>
{
    /// <summary>Longest period one report may cover (keeps every report a bounded query).</summary>
    public const int MaxDays = 366;

    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public RunReportQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<ReportResult> Handle(RunReportQuery q, CancellationToken ct)
    {
        var def = ReportCatalog.Find(q.Key) ?? throw new NotFoundException($"Unknown report '{q.Key}'.");
        if (!ReportAccess.CanRun(_user, def)) throw new ForbiddenAccessException("You are not allowed to run this report.");

        var tz = _clock.LocalTimeZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, tz));
        var to = q.To ?? today;
        var from = def.PeriodMode == ReportPeriodMode.Range ? q.From ?? new DateOnly(to.Year, to.Month, 1) : to;
        if (from > to) throw new InvalidOperationException("The start date must not be after the end date.");
        if (to.DayNumber - from.DayNumber + 1 > MaxDays) throw new InvalidOperationException($"Choose a period of at most {MaxDays} days.");

        var groupBy = def.GroupBy.Count == 0 ? null
            : def.GroupBy.FirstOrDefault(g => string.Equals(g.Key, q.GroupBy, StringComparison.OrdinalIgnoreCase))?.Key ?? def.GroupBy[0].Key;

        var ctx = new ReportContext(_db, _user, tz, from, to,
            Utc(from, tz), Utc(to.AddDays(1), tz), groupBy, _clock.UtcNow);

        var result = def.Key switch
        {
            "revenue" => await FinanceReports.RevenueAsync(ctx, ct),
            "collections" => await FinanceReports.CollectionsAsync(ctx, ct),
            "receivables-aging" => await FinanceReports.ReceivablesAgingAsync(ctx, ct),
            "pharmacy-margin" => await PharmacyReports.MarginAsync(ctx, ct),
            "stock-valuation" => await PharmacyReports.StockValuationAsync(ctx, ct),
            "morbidity-icd10" => await ClinicalReports.MorbidityAsync(ctx, ct),
            "bed-occupancy" => await ClinicalReports.BedOccupancyAsync(ctx, ct),
            "appointments" => await OperationsReports.AppointmentsAsync(ctx, ct),
            "lab-workload" => await OperationsReports.LabWorkloadAsync(ctx, ct),
            _ => throw new NotFoundException($"Unknown report '{q.Key}'.")
        };

        return new ReportResult
        {
            Key = def.Key,
            Title = def.Title,
            Subtitle = result.Subtitle ?? def.PeriodMode switch
            {
                ReportPeriodMode.Range => $"{from:dd.MM.yyyy} – {to:dd.MM.yyyy}",
                ReportPeriodMode.AsOf => $"As of {to:dd.MM.yyyy}",
                _ => $"As of {TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, tz):dd.MM.yyyy HH:mm}"
            },
            From = def.PeriodMode == ReportPeriodMode.Range ? from.ToDateTime(TimeOnly.MinValue) : null,
            To = def.PeriodMode == ReportPeriodMode.None ? null : to.ToDateTime(TimeOnly.MinValue),
            GroupBy = groupBy,
            Columns = result.Columns,
            Rows = result.Rows,
            Totals = result.Totals,
            Kpis = result.Kpis,
            Chart = result.Chart,
            Note = result.Note,
            GeneratedAt = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, tz),
            GeneratedBy = _user.UserName
        };
    }

    private static DateTime Utc(DateOnly localDay, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDay.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), tz);
}

public sealed class ExportReportQueryHandler : IRequestHandler<ExportReportQuery, PdfDocumentResult>
{
    private readonly IMediator _mediator;
    private readonly IReportExporter _exporter;
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public ExportReportQueryHandler(IMediator mediator, IReportExporter exporter, IHrmsDbContext db, ICurrentUserService user)
    {
        _mediator = mediator;
        _exporter = exporter;
        _db = db;
        _user = user;
    }

    public async Task<PdfDocumentResult> Handle(ExportReportQuery q, CancellationToken ct)
    {
        var report = await _mediator.Send(new RunReportQuery(q.Key, q.From, q.To, q.GroupBy), ct);
        var stamp = report.GeneratedAt.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
        if (string.Equals(q.Format, "xlsx", StringComparison.OrdinalIgnoreCase))
            return new PdfDocumentResult($"{report.Key}-{stamp}.xlsx", _exporter.ToXlsx(report));

        var header = await ReportHeader.ForUserAsync(_db, _user, ct);
        return new PdfDocumentResult($"{report.Key}-{stamp}.pdf", _exporter.ToPdf(report, header));
    }
}

internal static class ReportHeader
{
    public static async Task<DocumentHeader> ForUserAsync(IHrmsDbContext db, ICurrentUserService user, CancellationToken ct, int? facilityId = null)
    {
        string? facility = null;
        var hospitalId = user.HospitalId;
        if (facilityId is int fid)
        {
            var f = await db.Facilities.AsNoTracking().Where(x => x.Id == fid).Select(x => new { x.Name, x.HospitalId }).FirstOrDefaultAsync(ct);
            facility = f?.Name;
            hospitalId ??= f?.HospitalId;
        }
        var h = hospitalId is int hid
            ? await db.Hospitals.AsNoTracking().Where(x => x.Id == hid).Select(x => new { x.Name, x.Address }).FirstOrDefaultAsync(ct)
            : null;
        return new DocumentHeader(h?.Name ?? "Hospital", h?.Address, facility);
    }
}

// ───────────────────────────── building blocks ─────────────────────────────

internal sealed record ReportContext(
    IHrmsDbContext Db, ICurrentUserService User, TimeZoneInfo Tz,
    DateOnly From, DateOnly To, DateTime FromUtc, DateTime ToUtcExclusive, string? GroupBy, DateTime NowUtc)
{
    public DateOnly LocalDay(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Tz));

    public int Days => To.DayNumber - From.DayNumber + 1;
}

internal sealed record ReportBody(
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    IReadOnlyDictionary<string, object?>? Totals = null,
    IReadOnlyList<ReportKpi>? KpiList = null,
    ReportChart? Chart = null,
    string? Note = null,
    string? Subtitle = null)
{
    public IReadOnlyList<ReportKpi> Kpis => KpiList ?? [];
}

internal static class R
{
    private static readonly CultureInfo Eu = CultureInfo.GetCultureInfo("de-DE");

    public static ReportColumn Text(string key, string title) => new(key, title, ReportValueKind.Text);
    public static ReportColumn Int(string key, string title) => new(key, title, ReportValueKind.Integer);
    public static ReportColumn Dec(string key, string title) => new(key, title, ReportValueKind.Decimal);
    public static ReportColumn Money(string key, string title) => new(key, title, ReportValueKind.Money);
    public static ReportColumn Pct(string key, string title) => new(key, title, ReportValueKind.Percent);

    public static Dictionary<string, object?> Row(params (string Key, object? Value)[] cells) =>
        cells.ToDictionary(c => c.Key, c => c.Value);

    public static string Eur(decimal v) => v.ToString("N2", Eu) + " €";
    public static string Num(decimal v) => v.ToString("N0", Eu);
    public static string Percent(decimal? v) => v is null ? "–" : v.Value.ToString("N1", Eu) + " %";
    public static decimal? Ratio(decimal part, decimal whole) => whole == 0 ? null : Math.Round(part * 100m / whole, 1);
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}

// ───────────────────────────── finance ─────────────────────────────

internal static class FinanceReports
{
    private static string KindOf(int? labItem, int? product, int? prescriptionItem) =>
        labItem is not null ? "Laboratory" : product is not null || prescriptionItem is not null ? "Pharmacy" : "Services";

    public static async Task<ReportBody> RevenueAsync(ReportContext c, CancellationToken ct)
    {
        // Join on Invoices so the hospital filter of invoices applies to their lines.
        var lines = await (
                from i in c.Db.InvoiceItems.AsNoTracking()
                join v in c.Db.Invoices.AsNoTracking() on i.InvoiceId equals v.Id
                where v.InvoiceDate >= c.FromUtc && v.InvoiceDate < c.ToUtcExclusive &&
                      v.Status != InvoiceStatus.Cancelled && v.Status != InvoiceStatus.Draft
                select new { v.Id, v.InvoiceDate, i.Description, i.LaboratoryOrderItemId, i.ProductId, i.PrescriptionItemId, i.Quantity, i.LineTotal })
            .ToListAsync(ct);
        var insurer = await c.Db.Invoices.AsNoTracking()
            .Where(v => v.InvoiceDate >= c.FromUtc && v.InvoiceDate < c.ToUtcExclusive && v.Status != InvoiceStatus.Cancelled && v.Status != InvoiceStatus.Draft)
            .SumAsync(v => (decimal?)v.InsurerAmount, ct) ?? 0m;

        var total = lines.Sum(l => l.LineTotal);
        var invoices = lines.Select(l => l.Id).Distinct().Count();

        List<Dictionary<string, object?>> rows;
        IReadOnlyList<ReportColumn> cols;
        ReportChart chart;
        switch (c.GroupBy)
        {
            case "category":
                cols = [R.Text("group", "Kind"), R.Int("lines", "Lines"), R.Money("billed", "Billed"), R.Pct("share", "Share")];
                rows = lines.GroupBy(l => KindOf(l.LaboratoryOrderItemId, l.ProductId, l.PrescriptionItemId))
                    .Select(g => R.Row(("group", g.Key), ("lines", g.Count()), ("billed", R.Round(g.Sum(x => x.LineTotal))), ("share", R.Ratio(g.Sum(x => x.LineTotal), total))))
                    .OrderByDescending(r => (decimal)r["billed"]!).ToList();
                chart = new ReportChart("Billed by kind", "group", "billed");
                break;
            case "item":
                cols = [R.Text("group", "Service / item"), R.Text("kind", "Kind"), R.Dec("quantity", "Quantity"), R.Money("billed", "Billed"), R.Pct("share", "Share")];
                rows = lines.GroupBy(l => (l.Description.Trim(), KindOf(l.LaboratoryOrderItemId, l.ProductId, l.PrescriptionItemId)))
                    .Select(g => R.Row(("group", g.Key.Item1), ("kind", g.Key.Item2), ("quantity", g.Sum(x => x.Quantity)),
                        ("billed", R.Round(g.Sum(x => x.LineTotal))), ("share", R.Ratio(g.Sum(x => x.LineTotal), total))))
                    .OrderByDescending(r => (decimal)r["billed"]!).ToList();
                chart = new ReportChart("Top items by billed amount", "group", "billed");
                break;
            default:
                cols = [R.Text("group", "Day"), R.Int("invoices", "Invoices"), R.Money("billed", "Billed")];
                var byDay = lines.GroupBy(l => c.LocalDay(l.InvoiceDate)).ToDictionary(g => g.Key);
                rows = Enumerable.Range(0, c.Days).Select(d => c.From.AddDays(d)).Select(day =>
                    byDay.TryGetValue(day, out var g)
                        ? R.Row(("group", day.ToString("dd.MM.yyyy")), ("invoices", g.Select(x => x.Id).Distinct().Count()), ("billed", R.Round(g.Sum(x => x.LineTotal))))
                        : R.Row(("group", day.ToString("dd.MM.yyyy")), ("invoices", 0), ("billed", 0m))).ToList();
                chart = new ReportChart("Billed per day", "group", "billed", MaxBars: 31);
                break;
        }

        return new ReportBody(cols, rows,
            R.Row(("group", "Total"), ("lines", lines.Count), ("invoices", invoices), ("billed", R.Round(total)), ("share", total == 0 ? null : 100m)),
            [
                new("Billed", R.Eur(total)),
                new("Invoices", R.Num(invoices)),
                new("Average invoice", invoices == 0 ? "–" : R.Eur(total / invoices)),
                new("Insurers' share", R.Eur(insurer), R.Percent(R.Ratio(insurer, total)) + " of billed"),
            ],
            chart);
    }

    public static async Task<ReportBody> CollectionsAsync(ReportContext c, CancellationToken ct)
    {
        var payments = await (
                from p in c.Db.Payments.AsNoTracking()
                join v in c.Db.Invoices.AsNoTracking() on p.InvoiceId equals v.Id
                where p.PaymentDate >= c.FromUtc && p.PaymentDate < c.ToUtcExclusive
                select new { p.PaymentDate, p.Amount, p.Method, Insurer = p.InsuranceClaimId != null })
            .ToListAsync(ct);

        static string Method(string? m, bool insurer) => insurer ? "Insurer transfer" : string.IsNullOrWhiteSpace(m) ? "Unspecified" : m.Trim();
        var total = payments.Sum(p => p.Amount);
        var fromInsurers = payments.Where(p => p.Insurer).Sum(p => p.Amount);
        var cash = payments.Where(p => !p.Insurer && string.Equals(p.Method?.Trim(), "Cash", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount);

        IReadOnlyList<ReportColumn> cols;
        List<Dictionary<string, object?>> rows;
        ReportChart chart;
        if (c.GroupBy == "day")
        {
            cols = [R.Text("group", "Day"), R.Int("payments", "Payments"), R.Money("patients", "From patients"), R.Money("insurers", "From insurers"), R.Money("amount", "Total")];
            var byDay = payments.GroupBy(p => c.LocalDay(p.PaymentDate)).ToDictionary(g => g.Key);
            rows = Enumerable.Range(0, c.Days).Select(d => c.From.AddDays(d)).Select(day =>
            {
                var g = byDay.GetValueOrDefault(day);
                return R.Row(("group", day.ToString("dd.MM.yyyy")), ("payments", g?.Count() ?? 0),
                    ("patients", R.Round(g?.Where(x => !x.Insurer).Sum(x => x.Amount) ?? 0)),
                    ("insurers", R.Round(g?.Where(x => x.Insurer).Sum(x => x.Amount) ?? 0)),
                    ("amount", R.Round(g?.Sum(x => x.Amount) ?? 0)));
            }).ToList();
            chart = new ReportChart("Collected per day", "group", "amount", MaxBars: 31);
        }
        else
        {
            cols = [R.Text("group", "Method"), R.Int("payments", "Payments"), R.Money("amount", "Amount"), R.Pct("share", "Share")];
            rows = payments.GroupBy(p => Method(p.Method, p.Insurer))
                .Select(g => R.Row(("group", g.Key), ("payments", g.Count()), ("amount", R.Round(g.Sum(x => x.Amount))), ("share", R.Ratio(g.Sum(x => x.Amount), total))))
                .OrderByDescending(r => (decimal)r["amount"]!).ToList();
            chart = new ReportChart("Collected by method", "group", "amount");
        }

        return new ReportBody(cols, rows,
            R.Row(("group", "Total"), ("payments", payments.Count), ("patients", R.Round(total - fromInsurers)), ("insurers", R.Round(fromInsurers)),
                ("amount", R.Round(total)), ("share", total == 0 ? null : 100m)),
            [
                new("Collected", R.Eur(total)),
                new("From patients", R.Eur(total - fromInsurers)),
                new("From insurers", R.Eur(fromInsurers)),
                new("Cash", R.Eur(cash), R.Percent(R.Ratio(cash, total)) + " of collected"),
            ],
            chart);
    }

    public static async Task<ReportBody> ReceivablesAgingAsync(ReportContext c, CancellationToken ct)
    {
        var asOf = c.ToUtcExclusive;
        // Patient share still open on each invoice, as it stood at the end of the chosen day.
        var invoices = await c.Db.Invoices.AsNoTracking()
            .Where(v => v.Status != InvoiceStatus.Cancelled && v.Status != InvoiceStatus.Draft && v.InvoiceDate < asOf)
            .Select(v => new
            {
                v.PatientId,
                v.InvoiceDate,
                PatientShare = v.TotalAmount - v.InsurerAmount,
                PatientPaid = c.Db.Payments.Where(p => p.InvoiceId == v.Id && p.InsuranceClaimId == null && p.PaymentDate < asOf).Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .Where(x => x.PatientShare - x.PatientPaid > 0.005m)
            .ToListAsync(ct);

        var patientIds = invoices.Select(i => i.PatientId).Distinct().ToList();
        var patients = await c.Db.Patients.AsNoTracking().Where(p => patientIds.Contains(p.Id))
            .Select(p => new { p.Id, p.FullName, p.MedicalRecordNumber, p.Phone }).ToDictionaryAsync(p => p.Id, ct);

        string Bucket(DateTime invoiceDate)
        {
            var days = (asOf - invoiceDate).TotalDays;
            return days <= 30 ? "d0" : days <= 60 ? "d31" : days <= 90 ? "d61" : "d90";
        }

        var rows = invoices.GroupBy(i => i.PatientId).Select(g =>
        {
            var p = patients.GetValueOrDefault(g.Key);
            decimal Sum(string b) => R.Round(g.Where(x => Bucket(x.InvoiceDate) == b).Sum(x => x.PatientShare - x.PatientPaid));
            return R.Row(("patient", p?.FullName ?? $"#{g.Key}"), ("mrn", p?.MedicalRecordNumber), ("phone", p?.Phone), ("invoices", g.Count()),
                ("d0", Sum("d0")), ("d31", Sum("d31")), ("d61", Sum("d61")), ("d90", Sum("d90")),
                ("total", R.Round(g.Sum(x => x.PatientShare - x.PatientPaid))));
        }).OrderByDescending(r => (decimal)r["total"]!).ToList();

        decimal Col(string k) => rows.Sum(r => (decimal)r[k]!);
        var total = Col("total");
        var buckets = new[] { ("d0", "0–30 days"), ("d31", "31–60 days"), ("d61", "61–90 days"), ("d90", "Over 90 days") };
        return new ReportBody(
            [R.Text("patient", "Patient"), R.Text("mrn", "MRN"), R.Text("phone", "Phone"), R.Int("invoices", "Invoices"),
             R.Money("d0", "0–30 days"), R.Money("d31", "31–60"), R.Money("d61", "61–90"), R.Money("d90", "Over 90"), R.Money("total", "Total")],
            rows,
            R.Row(("patient", "Total"), ("invoices", rows.Sum(r => (int)r["invoices"]!)),
                ("d0", Col("d0")), ("d31", Col("d31")), ("d61", Col("d61")), ("d90", Col("d90")), ("total", total)),
            [
                new("Owed by patients", R.Eur(total)),
                new("Patients with a balance", R.Num(rows.Count)),
                new("Over 90 days", R.Eur(Col("d90")), R.Percent(R.Ratio(Col("d90"), total)) + " of the total"),
                new("Average balance", rows.Count == 0 ? "–" : R.Eur(total / rows.Count)),
            ],
            new ReportChart("Largest balances", "patient", "total"),
            Note: "Only the patient's share is counted; what insurers owe is followed on the insurance claims page.",
            Subtitle: string.Join(" · ", buckets.Select(b => $"{b.Item2}: {R.Eur(Col(b.Item1))}")) is var s ? $"As of {c.To:dd.MM.yyyy} · {s}" : null);
    }
}

// ───────────────────────────── pharmacy ─────────────────────────────

internal static class PharmacyReports
{
    public static async Task<ReportBody> MarginAsync(ReportContext c, CancellationToken ct)
    {
        var lines = await (
                from i in c.Db.InvoiceItems.AsNoTracking()
                join v in c.Db.Invoices.AsNoTracking() on i.InvoiceId equals v.Id
                where i.ProductId != null && v.InvoiceDate >= c.FromUtc && v.InvoiceDate < c.ToUtcExclusive &&
                      v.Status != InvoiceStatus.Cancelled && v.Status != InvoiceStatus.Draft
                select new { ProductId = i.ProductId!.Value, i.Description, i.Quantity, i.LineTotal, i.LineCost })
            .ToListAsync(ct);

        var rows = lines.GroupBy(l => l.ProductId).Select(g =>
        {
            var revenue = g.Sum(x => x.LineTotal);
            var cost = g.Sum(x => x.LineCost ?? 0m);
            return R.Row(("product", g.First().Description), ("quantity", g.Sum(x => x.Quantity)), ("revenue", R.Round(revenue)),
                ("cost", R.Round(cost)), ("margin", R.Round(revenue - cost)), ("marginPct", R.Ratio(revenue - cost, revenue)));
        }).OrderByDescending(r => (decimal)r["revenue"]!).ToList();

        var rev = lines.Sum(x => x.LineTotal);
        var cogs = lines.Sum(x => x.LineCost ?? 0m);
        var missingCost = lines.Count(x => x.LineCost is null);
        return new ReportBody(
            [R.Text("product", "Medicine"), R.Dec("quantity", "Quantity"), R.Money("revenue", "Revenue"), R.Money("cost", "Cost of goods"),
             R.Money("margin", "Gross margin"), R.Pct("marginPct", "Margin %")],
            rows,
            R.Row(("product", "Total"), ("quantity", lines.Sum(x => x.Quantity)), ("revenue", R.Round(rev)), ("cost", R.Round(cogs)),
                ("margin", R.Round(rev - cogs)), ("marginPct", R.Ratio(rev - cogs, rev))),
            [
                new("Revenue", R.Eur(rev)),
                new("Cost of goods", R.Eur(cogs)),
                new("Gross margin", R.Eur(rev - cogs), R.Percent(R.Ratio(rev - cogs, rev))),
                new("Medicines sold", R.Num(rows.Count)),
            ],
            new ReportChart("Top medicines by revenue", "product", "revenue"),
            Note: missingCost > 0 ? $"{missingCost} sale line(s) have no recorded cost and count as zero cost." : null);
    }

    public static async Task<ReportBody> StockValuationAsync(ReportContext c, CancellationToken ct)
    {
        var today = c.NowUtc.Date;
        var batches = await c.Db.StockBatches.AsNoTracking()
            .Where(b => b.QuantityOnHand > 0)
            .Select(b => new { b.ProductId, b.Product.Name, b.Product.Code, b.Product.DefaultSalePrice, b.QuantityOnHand, b.UnitCost, b.ExpiryDate })
            .ToListAsync(ct);

        var rows = batches.GroupBy(b => b.ProductId).Select(g =>
        {
            var usable = g.Where(b => b.ExpiryDate == null || b.ExpiryDate >= today).ToList();
            var expired = g.Where(b => b.ExpiryDate < today).Sum(b => b.QuantityOnHand);
            var nearest = usable.Where(b => b.ExpiryDate != null).Select(b => b.ExpiryDate).Min();
            return R.Row(("code", g.First().Code), ("product", g.First().Name), ("onHand", g.Sum(b => b.QuantityOnHand)),
                ("costValue", R.Round(g.Sum(b => b.QuantityOnHand * (b.UnitCost ?? 0m)))),
                ("saleValue", R.Round(g.Sum(b => b.QuantityOnHand * (b.DefaultSalePrice ?? 0m)))),
                ("nearestExpiry", nearest?.ToString("dd.MM.yyyy")), ("expired", expired));
        }).OrderByDescending(r => (decimal)r["costValue"]!).ToList();

        var cost = rows.Sum(r => (decimal)r["costValue"]!);
        var sale = rows.Sum(r => (decimal)r["saleValue"]!);
        var expiredValue = batches.Where(b => b.ExpiryDate < today).Sum(b => b.QuantityOnHand * (b.UnitCost ?? 0m));
        var soon = batches.Where(b => b.ExpiryDate >= today && b.ExpiryDate < today.AddDays(90)).Sum(b => b.QuantityOnHand * (b.UnitCost ?? 0m));
        return new ReportBody(
            [R.Text("code", "Code"), R.Text("product", "Medicine"), R.Int("onHand", "On hand"), R.Money("costValue", "Value at cost"),
             R.Money("saleValue", "Value at sale price"), R.Text("nearestExpiry", "Nearest expiry"), R.Int("expired", "Expired qty")],
            rows,
            R.Row(("product", "Total"), ("onHand", rows.Sum(r => (int)r["onHand"]!)), ("costValue", cost), ("saleValue", sale),
                ("expired", rows.Sum(r => (int)r["expired"]!))),
            [
                new("Stock at cost", R.Eur(cost)),
                new("Stock at sale price", R.Eur(sale), "potential margin " + R.Eur(sale - cost)),
                new("Expired (at cost)", R.Eur(expiredValue), "remove from shelves"),
                new("Expiring within 90 days", R.Eur(soon)),
            ],
            new ReportChart("Largest stock values", "product", "costValue"));
    }
}

// ───────────────────────────── clinical ─────────────────────────────

internal static class ClinicalReports
{
    private static string AgeGroup(DateTime? dob, DateTime at)
    {
        if (dob is not DateTime d) return "unknown";
        var age = at.Year - d.Year - (at.DayOfYear < d.DayOfYear ? 1 : 0);
        return age < 15 ? "a0" : age < 65 ? "a15" : "a65";
    }

    public static async Task<ReportBody> MorbidityAsync(ReportContext c, CancellationToken ct)
    {
        var visits = await (
                from v in c.Db.Visits.AsNoTracking()
                join p in c.Db.Patients.AsNoTracking() on v.PatientId equals p.Id
                where v.VisitDate >= c.FromUtc && v.VisitDate < c.ToUtcExclusive
                select new { Code = v.DiagnosisCode, At = v.VisitDate, p.Gender, p.DateOfBirth, Inpatient = false })
            .ToListAsync(ct);
        var discharges = await (
                from a in c.Db.Admissions.AsNoTracking()
                join p in c.Db.Patients.AsNoTracking() on a.PatientId equals p.Id
                where a.DischargedAt >= c.FromUtc && a.DischargedAt < c.ToUtcExclusive
                select new { Code = a.DischargeDiagnosisCode ?? a.AdmittingDiagnosisCode, At = a.DischargedAt!.Value, p.Gender, p.DateOfBirth, Inpatient = true })
            .ToListAsync(ct);

        var all = visits.Concat(discharges).ToList();
        var coded = all.Where(x => !string.IsNullOrWhiteSpace(x.Code)).ToList();
        var codes = coded.Select(x => x.Code!.Trim().ToUpperInvariant()).Distinct().ToList();
        var titles = await c.Db.Icd10Codes.AsNoTracking().Where(i => codes.Contains(i.Code))
            .Select(i => new { i.Code, Title = i.LocalTitle ?? i.Title }).ToDictionaryAsync(i => i.Code, i => i.Title, ct);

        var rows = coded.GroupBy(x => x.Code!.Trim().ToUpperInvariant()).Select(g => R.Row(
                ("code", g.Key), ("diagnosis", titles.GetValueOrDefault(g.Key) ?? "–"),
                ("visits", g.Count(x => !x.Inpatient)), ("discharges", g.Count(x => x.Inpatient)), ("total", g.Count()),
                ("male", g.Count(x => x.Gender == Gender.Male)), ("female", g.Count(x => x.Gender == Gender.Female)),
                ("a0", g.Count(x => AgeGroup(x.DateOfBirth, x.At) == "a0")), ("a15", g.Count(x => AgeGroup(x.DateOfBirth, x.At) == "a15")),
                ("a65", g.Count(x => AgeGroup(x.DateOfBirth, x.At) == "a65"))))
            .OrderByDescending(r => (int)r["total"]!).ThenBy(r => (string)r["code"]!).ToList();

        int Sum(string k) => rows.Sum(r => (int)r[k]!);
        var uncoded = all.Count - coded.Count;
        return new ReportBody(
            [R.Text("code", "ICD-10"), R.Text("diagnosis", "Diagnosis"), R.Int("visits", "Visits"), R.Int("discharges", "Discharges"),
             R.Int("total", "Total"), R.Int("male", "Male"), R.Int("female", "Female"), R.Int("a0", "0–14"), R.Int("a15", "15–64"), R.Int("a65", "65+")],
            rows,
            R.Row(("code", "Total"), ("visits", Sum("visits")), ("discharges", Sum("discharges")), ("total", Sum("total")),
                ("male", Sum("male")), ("female", Sum("female")), ("a0", Sum("a0")), ("a15", Sum("a15")), ("a65", Sum("a65"))),
            [
                new("Coded encounters", R.Num(coded.Count)),
                new("Distinct diagnoses", R.Num(rows.Count)),
                new("Without ICD-10 code", R.Num(uncoded), R.Percent(R.Ratio(uncoded, all.Count)) + " of encounters"),
                new("Most frequent", rows.Count == 0 ? "–" : $"{rows[0]["code"]} ({rows[0]["total"]})"),
            ],
            new ReportChart("Most frequent diagnoses", "code", "total"),
            Note: uncoded > 0 ? "Encounters without an ICD-10 code are not in the table; code them on the visit or discharge to include them." : null);
    }

    public static async Task<ReportBody> BedOccupancyAsync(ReportContext c, CancellationToken ct)
    {
        // Wards are not covered by the hospital filter: scope them through their facility.
        var user = c.User;
        var wards = await c.Db.Wards.AsNoTracking()
            .Where(w => user.IsSuperAdmin || c.Db.Facilities.Any(f => f.Id == w.FacilityId && f.HospitalId == user.HospitalId))
            .Select(w => new { w.Id, w.Name, Beds = c.Db.Beds.Count(b => b.WardId == w.Id && b.IsActive) })
            .ToListAsync(ct);
        var stays = await c.Db.Admissions.AsNoTracking()
            .Where(a => a.AdmittedAt < c.ToUtcExclusive && (a.DischargedAt == null || a.DischargedAt > c.FromUtc))
            .Select(a => new { a.WardId, a.AdmittedAt, a.DischargedAt })
            .ToListAsync(ct);

        var end = c.ToUtcExclusive < c.NowUtc ? c.ToUtcExclusive : c.NowUtc;   // do not count the future
        double Overlap(DateTime s, DateTime? e)
        {
            var from = s > c.FromUtc ? s : c.FromUtc;
            var to = e is DateTime d && d < end ? d : end;
            return to > from ? (to - from).TotalDays : 0;
        }

        var periodDays = Math.Max(0, (end - c.FromUtc).TotalDays);
        var rows = wards.Select(w =>
        {
            var ws = stays.Where(s => s.WardId == w.Id).ToList();
            var bedDays = (decimal)ws.Sum(s => Overlap(s.AdmittedAt, s.DischargedAt));
            var discharged = ws.Where(s => s.DischargedAt >= c.FromUtc && s.DischargedAt < c.ToUtcExclusive).ToList();
            var alos = discharged.Count == 0 ? (decimal?)null
                : Math.Round((decimal)discharged.Average(s => (s.DischargedAt!.Value - s.AdmittedAt).TotalDays), 1);
            var capacity = (decimal)(w.Beds * periodDays);
            return R.Row(("ward", w.Name), ("beds", w.Beds), ("admissions", ws.Count(s => s.AdmittedAt >= c.FromUtc)),
                ("discharges", discharged.Count), ("bedDays", Math.Round(bedDays, 1)), ("occupancy", R.Ratio(bedDays, capacity)), ("alos", alos));
        }).OrderByDescending(r => (decimal?)r["occupancy"] ?? -1).ToList();

        var totalBeds = rows.Sum(r => (int)r["beds"]!);
        var totalBedDays = rows.Sum(r => (decimal)r["bedDays"]!);
        var allDischarged = stays.Where(s => s.DischargedAt >= c.FromUtc && s.DischargedAt < c.ToUtcExclusive).ToList();
        var alosAll = allDischarged.Count == 0 ? (decimal?)null
            : Math.Round((decimal)allDischarged.Average(s => (s.DischargedAt!.Value - s.AdmittedAt).TotalDays), 1);
        var occAll = R.Ratio(totalBedDays, (decimal)(totalBeds * periodDays));
        return new ReportBody(
            [R.Text("ward", "Ward"), R.Int("beds", "Beds"), R.Int("admissions", "Admissions"), R.Int("discharges", "Discharges"),
             R.Dec("bedDays", "Bed-days"), R.Pct("occupancy", "Occupancy"), R.Dec("alos", "Avg. stay (days)")],
            rows,
            R.Row(("ward", "Total"), ("beds", totalBeds), ("admissions", rows.Sum(r => (int)r["admissions"]!)),
                ("discharges", rows.Sum(r => (int)r["discharges"]!)), ("bedDays", totalBedDays), ("occupancy", occAll), ("alos", alosAll)),
            [
                new("Occupancy", R.Percent(occAll)),
                new("Bed-days used", totalBedDays.ToString("N1", CultureInfo.GetCultureInfo("de-DE"))),
                new("Average length of stay", alosAll is null ? "–" : alosAll.Value.ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) + " days"),
                new("Patients in bed now", R.Num(stays.Count(s => s.DischargedAt == null))),
            ],
            new ReportChart("Occupancy by ward (%)", "ward", "occupancy"),
            Note: "A stay counts towards the ward the patient is in now; transfers between wards are not split.");
    }
}

// ───────────────────────────── operations ─────────────────────────────

internal static class OperationsReports
{
    public static async Task<ReportBody> AppointmentsAsync(ReportContext c, CancellationToken ct)
    {
        var appts = await c.Db.Appointments.AsNoTracking()
            .Where(a => a.ScheduledStart >= c.FromUtc && a.ScheduledStart < c.ToUtcExclusive)
            .Select(a => new { a.DoctorId, a.Status })
            .ToListAsync(ct);
        var doctorIds = appts.Where(a => a.DoctorId != null).Select(a => a.DoctorId!.Value).Distinct().ToList();
        var names = await c.Db.StaffMembers.AsNoTracking().Where(s => doctorIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.FullName, ct);

        var rows = appts.GroupBy(a => a.DoctorId).Select(g =>
        {
            var noShow = g.Count(x => x.Status == AppointmentStatus.NoShow);
            var completed = g.Count(x => x.Status == AppointmentStatus.Completed);
            return R.Row(("doctor", g.Key is int id ? names.GetValueOrDefault(id, $"#{id}") : "No doctor"), ("booked", g.Count()),
                ("completed", completed), ("cancelled", g.Count(x => x.Status == AppointmentStatus.Cancelled)),
                ("noShow", noShow), ("open", g.Count(x => x.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)),
                ("noShowRate", R.Ratio(noShow, noShow + completed)));
        }).OrderByDescending(r => (int)r["booked"]!).ToList();

        int Sum(string k) => rows.Sum(r => (int)r[k]!);
        var rate = R.Ratio(Sum("noShow"), Sum("noShow") + Sum("completed"));
        return new ReportBody(
            [R.Text("doctor", "Doctor"), R.Int("booked", "Booked"), R.Int("completed", "Completed"), R.Int("cancelled", "Cancelled"),
             R.Int("noShow", "No-show"), R.Int("open", "Still open"), R.Pct("noShowRate", "No-show rate")],
            rows,
            R.Row(("doctor", "Total"), ("booked", Sum("booked")), ("completed", Sum("completed")), ("cancelled", Sum("cancelled")),
                ("noShow", Sum("noShow")), ("open", Sum("open")), ("noShowRate", rate)),
            [
                new("Booked", R.Num(Sum("booked"))),
                new("Completed", R.Num(Sum("completed"))),
                new("No-show rate", R.Percent(rate), "no-shows / (no-shows + completed)"),
                new("Cancelled", R.Num(Sum("cancelled")), R.Percent(R.Ratio(Sum("cancelled"), Sum("booked"))) + " of booked"),
            ],
            new ReportChart("Appointments per doctor", "doctor", "booked"));
    }

    public static async Task<ReportBody> LabWorkloadAsync(ReportContext c, CancellationToken ct)
    {
        var items = await (
                from i in c.Db.LaboratoryOrderItems.AsNoTracking()
                join o in c.Db.LaboratoryOrders.AsNoTracking() on i.LaboratoryOrderId equals o.Id
                where o.OrderedAt >= c.FromUtc && o.OrderedAt < c.ToUtcExclusive && o.Status != LaboratoryOrderStatus.Cancelled
                select new
                {
                    i.DiagnosticTestId,
                    Test = i.DiagnosticTest.Name,
                    i.Price,
                    HasResult = i.Results.Any(),
                    o.OrderedAt,
                    o.ValidatedAt,
                    Validated = o.Status == LaboratoryOrderStatus.Validated || o.Status == LaboratoryOrderStatus.Delivered
                })
            .ToListAsync(ct);

        decimal? Tat(IEnumerable<DateTime?> validated, IEnumerable<DateTime> ordered)
        {
            var pairs = ordered.Zip(validated).Where(p => p.Second != null).Select(p => (p.Second!.Value - p.First).TotalHours).ToList();
            return pairs.Count == 0 ? null : Math.Round((decimal)pairs.Average(), 1);
        }

        var rows = items.GroupBy(i => i.DiagnosticTestId).Select(g => R.Row(
                ("test", g.First().Test), ("ordered", g.Count()), ("resulted", g.Count(x => x.HasResult)),
                ("validated", g.Count(x => x.Validated)), ("pending", g.Count(x => !x.HasResult && !x.Validated)),
                ("tat", Tat(g.Select(x => x.ValidatedAt), g.Select(x => x.OrderedAt))), ("value", R.Round(g.Sum(x => x.Price)))))
            .OrderByDescending(r => (int)r["ordered"]!).ToList();

        int Sum(string k) => rows.Sum(r => (int)r[k]!);
        var tatAll = Tat(items.Select(x => x.ValidatedAt), items.Select(x => x.OrderedAt));
        return new ReportBody(
            [R.Text("test", "Test"), R.Int("ordered", "Ordered"), R.Int("resulted", "With result"), R.Int("validated", "Validated"),
             R.Int("pending", "Pending"), R.Dec("tat", "Avg. turnaround (h)"), R.Money("value", "Value")],
            rows,
            R.Row(("test", "Total"), ("ordered", Sum("ordered")), ("resulted", Sum("resulted")), ("validated", Sum("validated")),
                ("pending", Sum("pending")), ("tat", tatAll), ("value", rows.Sum(r => (decimal)r["value"]!))),
            [
                new("Tests ordered", R.Num(Sum("ordered"))),
                new("Validated", R.Num(Sum("validated")), R.Percent(R.Ratio(Sum("validated"), Sum("ordered"))) + " of ordered"),
                new("Still pending", R.Num(Sum("pending"))),
                new("Avg. turnaround", tatAll is null ? "–" : tatAll.Value.ToString("0.0", CultureInfo.GetCultureInfo("de-DE")) + " h", "order → validation"),
            ],
            new ReportChart("Most requested tests", "test", "ordered"));
    }
}
