using System.Globalization;
using System.Text;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Expenses;

public static class DailyCloseMath
{
    public static DateTime LocalDayStartUtc(DateTime localDate, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDate.Date, DateTimeKind.Unspecified), tz);

    public static (DateTime Start, DateTime End) DayUtc(DateOnly day, TimeZoneInfo tz)
    {
        var start = LocalDayStartUtc(day.ToDateTime(TimeOnly.MinValue), tz);
        return (start, LocalDayStartUtc(day.ToDateTime(TimeOnly.MinValue).AddDays(1), tz));
    }
}

public sealed record AmountByKeyDto(string Key, decimal Amount, int Count);

public sealed record DailyClosingInfoDto(int Id, DateTime ClosedAt, string? ClosedByName, string? Note);

public sealed record DailyCloseDto(
    DateOnly Date, int? FacilityId,
    int InvoicesCount, decimal InvoicedTotal,
    int DiscountsCount, decimal DiscountsTotal,
    int CreditNotesCount, decimal CreditNotesTotal,
    decimal CollectedTotal, decimal RefundsTotal, decimal NetCollected, decimal CashCollected,
    IReadOnlyList<AmountByKeyDto> CollectedByMethod,
    int ExpensesCount, decimal ExpensesTotal, decimal ExpensesPaidTotal, decimal CashPaidOut,
    IReadOnlyList<AmountByKeyDto> ExpensesByCategory,
    decimal NetCashFlow,
    int CashSessionsClosed, int CashSessionsOpen, decimal CashDifference,
    DailyClosingInfoDto? Closing);

// ───────────────────────────── summary ─────────────────────────────

public sealed record GetDailyCloseQuery(DateOnly? Date = null) : IRequest<DailyCloseDto>;

public sealed class GetDailyCloseQueryHandler : IRequestHandler<GetDailyCloseQuery, DailyCloseDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public GetDailyCloseQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock) { _db = db; _facility = facility; _clock = clock; }

    public Task<DailyCloseDto> Handle(GetDailyCloseQuery r, CancellationToken ct)
    {
        var day = r.Date ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone));
        return DailyCloseCalculator.BuildAsync(_db, day, _facility.ActiveFacilityId, _clock.LocalTimeZone, ct);
    }
}

internal static class DailyCloseCalculator
{
    public static async Task<DailyCloseDto> BuildAsync(IHrmsDbContext db, DateOnly day, int? facilityId, TimeZoneInfo tz, CancellationToken ct)
    {
        var (start, end) = DailyCloseMath.DayUtc(day, tz);

        var invoices = db.Invoices.AsNoTracking().Where(i => i.InvoiceDate >= start && i.InvoiceDate < end && i.Status != InvoiceStatus.Draft);
        var payments = db.Payments.AsNoTracking().Where(p => p.PaymentDate >= start && p.PaymentDate < end);
        var credits = db.CreditNotes.AsNoTracking().Where(c => c.IssuedAt >= start && c.IssuedAt < end);
        var discounts = db.InvoiceDiscounts.AsNoTracking().Where(d => d.Status == DiscountStatus.Approved && d.DecidedAt >= start && d.DecidedAt < end);
        var expenses = db.Expenses.AsNoTracking().Where(e => e.ExpenseDate >= start && e.ExpenseDate < end);
        var paidExpenses = db.Expenses.AsNoTracking().Where(e => e.PaidAt >= start && e.PaidAt < end);
        var sessions = db.CashRegisterSessions.AsNoTracking().Where(s => s.OpenedAt < end && (s.ClosedAt == null || s.ClosedAt >= start));
        if (facilityId is int f)
        {
            invoices = invoices.Where(i => i.FacilityId == f);
            payments = payments.Where(p => p.FacilityId == f);
            credits = credits.Where(c => c.FacilityId == f);
            discounts = discounts.Where(d => d.Invoice.FacilityId == f);
            expenses = expenses.Where(e => e.FacilityId == null || e.FacilityId == f);
            paidExpenses = paidExpenses.Where(e => e.FacilityId == null || e.FacilityId == f);
            sessions = sessions.Where(s => s.FacilityId == f);
        }

        var inv = await invoices.GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(i => i.TotalAmount + i.CreditedAmount + i.DiscountAmount) }).FirstOrDefaultAsync(ct);
        var pay = await payments.Select(p => new { p.Method, p.Amount }).ToListAsync(ct);
        var cn = await credits.GroupBy(_ => 1).Select(g => new { Count = g.Count(), Total = g.Sum(c => c.Amount) }).FirstOrDefaultAsync(ct);
        var disc = await discounts.GroupBy(_ => 1).Select(g => new { Count = g.Count(), Total = g.Sum(d => d.Amount) }).FirstOrDefaultAsync(ct);
        var exp = await expenses.Select(e => new { Category = e.Category.Name, e.Amount }).ToListAsync(ct);
        var expPaid = await paidExpenses.Select(e => new { e.Amount, e.PaymentMethod, Till = e.CashRegisterSessionId != null }).ToListAsync(ct);
        var sess = await sessions.Select(s => new { s.Status, s.ClosedAt, s.Difference }).ToListAsync(ct);

        string MethodOf(string? m) => CashRegisterCalculator.IsCash(m) ? CashRegisterCalculator.CashMethod : m!.Trim();
        var byMethod = pay.GroupBy(p => MethodOf(p.Method))
            .Select(g => new AmountByKeyDto(g.Key, g.Sum(x => x.Amount), g.Count()))
            .OrderByDescending(x => x.Amount).ToList();
        var collected = pay.Where(p => p.Amount > 0).Sum(p => p.Amount);
        var refunds = -pay.Where(p => p.Amount < 0).Sum(p => p.Amount);
        var cash = pay.Where(p => CashRegisterCalculator.IsCash(p.Method)).Sum(p => p.Amount);
        var expensesPaid = expPaid.Sum(e => e.Amount);

        var closing = await db.DailyClosings.AsNoTracking()
            .Where(c => c.BusinessDate == day && c.FacilityId == facilityId)
            .Select(c => new DailyClosingInfoDto(c.Id, c.ClosedAt, c.ClosedByName, c.Note))
            .FirstOrDefaultAsync(ct);

        return new DailyCloseDto(
            day, facilityId,
            inv?.Count ?? 0, inv?.Total ?? 0,
            disc?.Count ?? 0, disc?.Total ?? 0,
            cn?.Count ?? 0, cn?.Total ?? 0,
            collected, refunds, collected - refunds, cash, byMethod,
            exp.Count, exp.Sum(e => e.Amount), expensesPaid, expPaid.Where(e => e.Till).Sum(e => e.Amount),
            exp.GroupBy(e => e.Category).Select(g => new AmountByKeyDto(g.Key, g.Sum(x => x.Amount), g.Count())).OrderByDescending(x => x.Amount).ToList(),
            collected - refunds - expensesPaid,
            sess.Count(s => s.Status == CashRegisterSessionStatus.Closed && s.ClosedAt >= start && s.ClosedAt < end),
            sess.Count(s => s.Status == CashRegisterSessionStatus.Open),
            sess.Where(s => s.Status == CashRegisterSessionStatus.Closed && s.ClosedAt >= start && s.ClosedAt < end).Sum(s => s.Difference ?? 0),
            closing);
    }
}

// ───────────────────────────── close / reopen ─────────────────────────────

/// <summary>Confirms the day's figures. All cash register shifts of the day must be closed first.</summary>
public sealed record CloseDayCommand(DateOnly Date, string? Note) : IRequest<DailyCloseDto>;

public sealed class CloseDayCommandValidator : AbstractValidator<CloseDayCommand>
{
    public CloseDayCommandValidator() => RuleFor(x => x.Note).MaximumLength(1000);
}

public sealed class CloseDayCommandHandler : IRequestHandler<CloseDayCommand, DailyCloseDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public CloseDayCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    public async Task<DailyCloseDto> Handle(CloseDayCommand r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, tz));
        if (r.Date > today) throw new InvalidOperationException(Tr.T("A day in the future cannot be closed."));
        if (_user.HospitalId is null) throw new InvalidOperationException(Tr.T("Choose a hospital first."));
        var facilityId = _facility.ActiveFacilityId;
        if (await _db.DailyClosings.AnyAsync(c => c.BusinessDate == r.Date && c.FacilityId == facilityId, ct))
            throw new InvalidOperationException(Tr.T("This day is already closed."));

        var summary = await DailyCloseCalculator.BuildAsync(_db, r.Date, facilityId, tz, ct);
        if (summary.CashSessionsOpen > 0)
            throw new InvalidOperationException(Tr.F("{0} cash register shift(s) of this day are still open; close them first.", summary.CashSessionsOpen));

        _db.DailyClosings.Add(new DailyClosing
        {
            HospitalId = _user.HospitalId, FacilityId = facilityId, BusinessDate = r.Date,
            InvoicesCount = summary.InvoicesCount, InvoicedTotal = summary.InvoicedTotal, CollectedTotal = summary.NetCollected,
            CashCollected = summary.CashCollected, RefundsTotal = summary.RefundsTotal, DiscountsTotal = summary.DiscountsTotal,
            CreditNotesTotal = summary.CreditNotesTotal, ExpensesTotal = summary.ExpensesTotal, ExpensesPaidTotal = summary.ExpensesPaidTotal,
            CashDifference = summary.CashDifference,
            ClosedAt = _clock.UtcNow, ClosedByUserId = _user.UserId, ClosedByName = _user.UserName,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
        });
        await _db.SaveChangesAsync(ct);
        return await DailyCloseCalculator.BuildAsync(_db, r.Date, facilityId, tz, ct);
    }
}

public sealed record ReopenDayCommand(DateOnly Date) : IRequest<Unit>;

public sealed class ReopenDayCommandHandler : IRequestHandler<ReopenDayCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    public ReopenDayCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility) { _db = db; _user = user; _facility = facility; }

    public async Task<Unit> Handle(ReopenDayCommand r, CancellationToken ct)
    {
        if (!_user.IsSuperAdmin && !_user.IsInRole(SystemRoles.HospitalAdmin))
            throw new ForbiddenAccessException("Only an administrator reopens a closed day.");
        var c = await _db.DailyClosings.FirstOrDefaultAsync(x => x.BusinessDate == r.Date && x.FacilityId == _facility.ActiveFacilityId, ct)
                ?? throw new NotFoundException("This day is not closed.");
        c.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ───────────────────────────── accounting export ─────────────────────────────

public sealed record AccountingExportFile(string FileName, byte[] Content);

/// <summary>
/// Every money movement of the period as CSV for the accountant (semicolon-separated, UTF-8 with BOM so Excel reads it).
/// Amounts are signed from the hospital's point of view: invoices and receipts positive; discounts, credit notes,
/// refunds, expenses and expense payments negative.
/// </summary>
public sealed record GetAccountingExportQuery(DateOnly From, DateOnly To) : IRequest<AccountingExportFile>;

public sealed class GetAccountingExportQueryValidator : AbstractValidator<GetAccountingExportQuery>
{
    public GetAccountingExportQueryValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("The end date cannot be before the start date.");
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber <= 366).WithMessage("Export at most one year at a time.");
    }
}

public sealed class GetAccountingExportQueryHandler : IRequestHandler<GetAccountingExportQuery, AccountingExportFile>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public GetAccountingExportQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock) { _db = db; _facility = facility; _clock = clock; }

    private sealed record Row(DateTime At, string Type, string Document, string? Party, string? Account, string Description, decimal Amount, string? Method, string? Reference);

    public async Task<AccountingExportFile> Handle(GetAccountingExportQuery r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var start = DailyCloseMath.DayUtc(r.From, tz).Start;
        var end = DailyCloseMath.DayUtc(r.To, tz).End;
        var f = _facility.ActiveFacilityId;
        var rows = new List<Row>();

        var invoices = await _db.Invoices.AsNoTracking()
            .Where(i => i.InvoiceDate >= start && i.InvoiceDate < end && i.Status != InvoiceStatus.Draft && (f == null || i.FacilityId == f))
            .Select(i => new { i.InvoiceDate, i.InvoiceNumber, Patient = _db.Patients.Where(p => p.Id == i.PatientId).Select(p => p.FullName).FirstOrDefault(),
                Gross = i.TotalAmount + i.CreditedAmount + i.DiscountAmount, i.InsurerAmount })
            .ToListAsync(ct);
        rows.AddRange(invoices.Select(i => new Row(i.InvoiceDate, "INVOICE", i.InvoiceNumber, i.Patient, "REVENUE",
            i.InsurerAmount > 0 ? Tr.F("Invoice (insurer share {0})", i.InsurerAmount.ToString("0.00", CultureInfo.InvariantCulture)) : Tr.T("Invoice"),
            i.Gross, null, null)));

        var discounts = await _db.InvoiceDiscounts.AsNoTracking()
            .Where(d => d.Status == DiscountStatus.Approved && d.DecidedAt >= start && d.DecidedAt < end && (f == null || d.Invoice.FacilityId == f))
            .Select(d => new { d.DecidedAt, d.Invoice.InvoiceNumber, d.Amount, d.Reason, Patient = _db.Patients.Where(p => p.Id == d.Invoice.PatientId).Select(p => p.FullName).FirstOrDefault() })
            .ToListAsync(ct);
        rows.AddRange(discounts.Select(d => new Row(d.DecidedAt!.Value, "DISCOUNT", d.InvoiceNumber, d.Patient, "DISCOUNTS", d.Reason, -d.Amount, null, null)));

        var credits = await _db.CreditNotes.AsNoTracking()
            .Where(c => c.IssuedAt >= start && c.IssuedAt < end && (f == null || c.FacilityId == f))
            .Select(c => new { c.IssuedAt, c.Number, c.Amount, c.Reason, Invoice = c.Invoice.InvoiceNumber, Patient = _db.Patients.Where(p => p.Id == c.PatientId).Select(p => p.FullName).FirstOrDefault() })
            .ToListAsync(ct);
        rows.AddRange(credits.Select(c => new Row(c.IssuedAt, "CREDIT_NOTE", c.Number, c.Patient, "REVENUE", $"{c.Invoice}: {c.Reason}", -c.Amount, null, c.Invoice)));

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.PaymentDate >= start && p.PaymentDate < end && (f == null || p.FacilityId == f))
            .Select(p => new { p.PaymentDate, p.Invoice.InvoiceNumber, p.Amount, p.Method, p.Reference, Insurer = p.InsuranceClaimId != null,
                Patient = _db.Patients.Where(x => x.Id == p.Invoice.PatientId).Select(x => x.FullName).FirstOrDefault() })
            .ToListAsync(ct);
        rows.AddRange(payments.Select(p => new Row(p.PaymentDate, p.Amount < 0 ? "REFUND" : "PAYMENT", p.InvoiceNumber,
            p.Insurer ? Tr.T("Insurer") : p.Patient, "RECEIVABLES", p.Amount < 0 ? Tr.T("Refund") : Tr.T("Payment received"),
            p.Amount, string.IsNullOrWhiteSpace(p.Method) ? CashRegisterCalculator.CashMethod : p.Method, p.Reference)));

        var expenses = await _db.Expenses.AsNoTracking()
            .Where(e => ((e.ExpenseDate >= start && e.ExpenseDate < end) || (e.PaidAt >= start && e.PaidAt < end)) && (f == null || e.FacilityId == null || e.FacilityId == f))
            .Select(e => new { e.Id, e.ExpenseDate, e.PaidAt, e.Description, e.Amount, e.DocumentNumber, e.PaymentMethod, e.PaymentReference,
                Category = e.Category.Name, e.Category.AccountCode,
                Party = e.PayeeName ?? _db.Suppliers.Where(s => s.Id == e.SupplierId).Select(s => s.Name).FirstOrDefault() })
            .ToListAsync(ct);
        foreach (var e in expenses)
        {
            var doc = e.DocumentNumber ?? $"EXP-{e.Id}";
            if (e.ExpenseDate >= start && e.ExpenseDate < end)
                rows.Add(new Row(e.ExpenseDate, "EXPENSE", doc, e.Party, e.AccountCode ?? e.Category, e.Description, -e.Amount, null, null));
            if (e.PaidAt is DateTime paid && paid >= start && paid < end)
                rows.Add(new Row(paid, "EXPENSE_PAYMENT", doc, e.Party, "PAYABLES", e.Description, -e.Amount, e.PaymentMethod, e.PaymentReference));
        }

        // Stock leaving the shelves without a sale, at cost: a loss for write-offs, a credit due from the supplier for returns.
        var writeOffs = await _db.StockWriteOffs.AsNoTracking()
            .Where(w => w.PostedAt >= start && w.PostedAt < end && (f == null || w.FacilityId == null || w.FacilityId == f))
            .Select(w => new { w.PostedAt, w.Number, w.Kind, w.SupplierName, w.SupplierReference, w.Reason, w.TotalValue })
            .ToListAsync(ct);
        rows.AddRange(writeOffs.Select(w => w.Kind == HrmsH.Domain.Pharmacy.StockWriteOffKind.SupplierReturn
            ? new Row(w.PostedAt, "SUPPLIER_RETURN", w.Number, w.SupplierName, "SUPPLIER_CREDIT", w.Reason, w.TotalValue, null, w.SupplierReference)
            : new Row(w.PostedAt, "STOCK_WRITE_OFF", w.Number, null, "STOCK_LOSS", $"{w.Kind}: {w.Reason}", -w.TotalValue, null, null)));

        var sb = new StringBuilder();
        sb.AppendLine("Date;Time;Type;Document;Party;Account;Description;Amount;Method;Reference");
        foreach (var x in rows.OrderBy(x => x.At).ThenBy(x => x.Type))
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(x.At, DateTimeKind.Utc), tz);
            sb.Append(local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(';')
              .Append(local.ToString("HH:mm", CultureInfo.InvariantCulture)).Append(';')
              .Append(x.Type).Append(';')
              .Append(Csv(x.Document)).Append(';')
              .Append(Csv(x.Party)).Append(';')
              .Append(Csv(x.Account)).Append(';')
              .Append(Csv(x.Description)).Append(';')
              .Append(x.Amount.ToString("0.00", CultureInfo.InvariantCulture)).Append(';')
              .Append(Csv(x.Method)).Append(';')
              .Append(Csv(x.Reference)).AppendLine();
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return new AccountingExportFile($"kontabiliteti-{r.From:yyyyMMdd}-{r.To:yyyyMMdd}.csv", bytes);
    }

    /// <summary>Quotes when needed, and neutralises text a spreadsheet would run as a formula.</summary>
    internal static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var v = value.Replace("\r", " ").Replace("\n", " ");
        if (v[0] is '=' or '+' or '-' or '@' or '\t') v = "'" + v;
        return v.Contains(';') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
