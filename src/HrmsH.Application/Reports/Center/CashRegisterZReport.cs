using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using MediatR;

namespace HrmsH.Application.Reports.Center;

/// <summary>
/// End-of-shift "Z report" for one cash register session: totals per payment method, the cash count and every
/// payment taken. Access rules are those of the session itself (own shift, or a facility the user may access).
/// </summary>
public sealed record GetCashRegisterZReportQuery(int SessionId) : IRequest<PdfDocumentResult>;

public sealed class GetCashRegisterZReportQueryHandler : IRequestHandler<GetCashRegisterZReportQuery, PdfDocumentResult>
{
    private readonly IMediator _mediator;
    private readonly IReportExporter _exporter;
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetCashRegisterZReportQueryHandler(IMediator mediator, IReportExporter exporter, IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _mediator = mediator;
        _exporter = exporter;
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetCashRegisterZReportQuery q, CancellationToken ct)
    {
        var s = await _mediator.Send(new GetCashRegisterSessionByIdQuery(q.SessionId), ct);
        var report = Build(s, _clock.LocalTimeZone, _clock.UtcNow, _user.UserName);
        var header = await ReportHeader.ForUserAsync(_db, _user, ct, s.FacilityId);
        return new PdfDocumentResult($"Z-report-{s.Id:D5}.pdf", _exporter.ToPdf(report, header));
    }

    public static ReportResult Build(CashRegisterSessionDto s, TimeZoneInfo tz, DateTime nowUtc, string? printedBy)
    {
        DateTime Local(DateTime d) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(d, DateTimeKind.Utc), tz);
        var closed = s.Status == CashRegisterSessionStatus.Closed;
        var kpis = new List<ReportKpi>
        {
            new("Opening balance", R.Eur(s.OpeningBalance)),
            new("Collected", R.Eur(s.TotalCollected), $"{s.PaymentsCount} payment(s)"),
            new("Expected cash in drawer", R.Eur(s.ExpectedCash), "opening + cash payments"),
            new("Counted cash", s.CountedCash is decimal counted ? R.Eur(counted) : "not counted yet"),
            new("Difference", s.Difference is decimal d ? (d > 0 ? "+" : "") + R.Eur(d) : "–", s.Difference switch
            {
                null => null,
                0m => "balanced",
                > 0m => "surplus",
                _ => "shortage"
            }),
        };
        kpis.AddRange(s.ByMethod.Select(m => new ReportKpi(m.Method, R.Eur(m.Amount), $"{m.Count} payment(s)")));

        return new ReportResult
        {
            Key = "z-report",
            Title = closed ? $"Z report – shift #{s.Id}" : $"X report (shift still open) – shift #{s.Id}",
            Subtitle = $"Opened {Local(s.OpenedAt):dd.MM.yyyy HH:mm} by {s.OpenedByName}" +
                       (s.ClosedAt is DateTime c ? $" · closed {Local(c):dd.MM.yyyy HH:mm} by {s.ClosedByName}" : ""),
            Columns =
            [
                R.Text("time", "Time"), R.Text("invoice", "Invoice"), R.Text("patient", "Patient"),
                R.Text("method", "Method"), R.Text("reference", "Reference"), R.Money("amount", "Amount")
            ],
            Rows = s.Payments.OrderBy(p => p.PaymentDate).Select(p => (IReadOnlyDictionary<string, object?>)R.Row(
                ("time", Local(p.PaymentDate).ToString("dd.MM HH:mm")), ("invoice", p.InvoiceNumber), ("patient", p.PatientName),
                ("method", p.Method ?? "–"), ("reference", p.Reference), ("amount", p.Amount))).ToList(),
            Totals = R.Row(("time", "Total"), ("amount", s.TotalCollected)),
            Kpis = kpis,
            Note = string.Join(" ", new[] { s.OpeningNotes is { Length: > 0 } o ? $"Opening note: {o}." : null,
                                            s.ClosingNotes is { Length: > 0 } n ? $"Closing note: {n}." : null }.Where(x => x != null)) is { Length: > 0 } note ? note : null,
            EmptyMessage = "No payments were recorded in this shift.",
            GeneratedAt = Local(nowUtc),
            GeneratedBy = printedBy,
        };
    }
}
