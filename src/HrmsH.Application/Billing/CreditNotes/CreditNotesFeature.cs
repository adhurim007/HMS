using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.CreditNotes;

public sealed record CreditNoteLineDto(int Id, int? InvoiceItemId, string Description, decimal Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record CreditNoteDto(
    int Id, string Number, int InvoiceId, string InvoiceNumber, int PatientId, DateTime IssuedAt, string? IssuedByName, string Reason,
    decimal Amount, decimal RefundAmount, string? RefundMethod, int? RefundPaymentId, IReadOnlyList<CreditNoteLineDto> Lines);

/// <summary>An invoice line with what can still be credited.</summary>
public sealed record CreditableItemDto(int InvoiceItemId, string Description, decimal Quantity, decimal CreditedQuantity, decimal UnitPrice, decimal LineTotal)
{
    public decimal RemainingQuantity => Quantity - CreditedQuantity;
}

/// <summary>Everything the credit-note form needs for one invoice.</summary>
public sealed record InvoiceCreditInfoDto(
    int InvoiceId, string InvoiceNumber, decimal OriginalAmount, decimal CreditedAmount, decimal TotalAmount, decimal PaidAmount,
    bool CanCredit, string? BlockedReason, IReadOnlyList<CreditableItemDto> Items, IReadOnlyList<CreditNoteDto> CreditNotes);

/// <summary>A line to credit: an invoice line (with quantity), or a free amount with a description (discount, goodwill).</summary>
public sealed record CreditLineInput(int? InvoiceItemId, decimal? Quantity, string? Description, decimal? Amount);

internal static class CreditNoteData
{
    public static CreditNoteDto ToDto(CreditNote n, string invoiceNumber) => new(
        n.Id, n.Number, n.InvoiceId, invoiceNumber, n.PatientId, n.IssuedAt, n.IssuedByName, n.Reason, n.Amount, n.RefundAmount, n.RefundMethod,
        n.RefundPaymentId, n.Lines.OrderBy(l => l.Id).Select(l => new CreditNoteLineDto(l.Id, l.InvoiceItemId, l.Description, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());

    /// <summary>Why this invoice cannot get a credit note (null when it can).</summary>
    public static async Task<string?> BlockedReasonAsync(IHrmsDbContext db, Invoice invoice, CancellationToken ct)
    {
        if (invoice.Status == InvoiceStatus.Cancelled || invoice.TotalAmount <= 0) return Tr.T("The invoice is already fully credited or cancelled.");
        if (invoice.InsurerAmount > 0) return Tr.T("Invoices with an insurance share are corrected through the insurance claim.");
        if (await db.InstallmentPlans.AnyAsync(p => p.InvoiceId == invoice.Id && p.Status == InstallmentPlanStatus.Active, ct))
            return Tr.T("Cancel the active installment plan of this invoice first.");
        return null;
    }

    public static async Task<Dictionary<int, decimal>> CreditedQuantitiesAsync(IHrmsDbContext db, int invoiceId, CancellationToken ct) =>
        await db.CreditNotes.Where(n => n.InvoiceId == invoiceId).SelectMany(n => n.Lines)
            .Where(l => l.InvoiceItemId != null)
            .GroupBy(l => l.InvoiceItemId!.Value)
            .Select(g => new { g.Key, Qty = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Qty, ct);
}

// ───────────────────────────── queries ─────────────────────────────

public sealed record GetInvoiceCreditInfoQuery(int InvoiceId) : IRequest<InvoiceCreditInfoDto>;

public sealed class GetInvoiceCreditInfoQueryHandler : IRequestHandler<GetInvoiceCreditInfoQuery, InvoiceCreditInfoDto>
{
    private readonly IHrmsDbContext _db;
    public GetInvoiceCreditInfoQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<InvoiceCreditInfoDto> Handle(GetInvoiceCreditInfoQuery r, CancellationToken ct)
    {
        var invoice = await _db.Invoices.AsNoTracking().Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == r.InvoiceId, ct)
            ?? throw new NotFoundException(Tr.T("Invoice not found."));
        var credited = await CreditNoteData.CreditedQuantitiesAsync(_db, invoice.Id, ct);
        var notes = await _db.CreditNotes.AsNoTracking().Include(n => n.Lines).Where(n => n.InvoiceId == invoice.Id)
            .OrderBy(n => n.IssuedAt).ToListAsync(ct);
        var blocked = await CreditNoteData.BlockedReasonAsync(_db, invoice, ct);

        return new InvoiceCreditInfoDto(
            invoice.Id, invoice.InvoiceNumber, invoice.TotalAmount + invoice.CreditedAmount + invoice.DiscountAmount, invoice.CreditedAmount, invoice.TotalAmount,
            invoice.PaidAmount, blocked is null, blocked,
            invoice.Items.Where(i => !i.IsDeleted).OrderBy(i => i.Id)
                .Select(i => new CreditableItemDto(i.Id, i.Description, i.Quantity, credited.GetValueOrDefault(i.Id), i.UnitPrice, i.LineTotal)).ToList(),
            notes.Select(n => CreditNoteData.ToDto(n, invoice.InvoiceNumber)).ToList());
    }
}

// ───────────────────────────── command ─────────────────────────────

/// <summary>
/// Issues a credit note. <see cref="FullCredit"/> credits everything still on the invoice; otherwise <see cref="Lines"/> say what.
/// The invoice amount drops by the credit; money already paid above the new amount is refunded (negative payment).
/// </summary>
public sealed record IssueCreditNoteCommand(int InvoiceId, string Reason, bool FullCredit, IReadOnlyList<CreditLineInput>? Lines, string? RefundMethod)
    : IRequest<CreditNoteDto>;

public sealed class IssueCreditNoteCommandValidator : AbstractValidator<IssueCreditNoteCommand>
{
    public IssueCreditNoteCommandValidator()
    {
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage(Tr.T("Write the reason for the credit note.")).MaximumLength(500);
        RuleFor(x => x.RefundMethod).Must(HrmsH.Application.Billing.Payments.PaymentRules.IsPatientMethod).WithMessage("Choose how the money is returned: cash, card, POS or bank transfer.");
        RuleFor(x => x).Must(x => x.FullCredit || (x.Lines?.Count ?? 0) > 0).WithMessage(Tr.T("Choose what to credit."));
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Quantity).GreaterThan(0).When(x => x.InvoiceItemId.HasValue);
            l.RuleFor(x => x.Amount).GreaterThan(0).When(x => !x.InvoiceItemId.HasValue)
                .WithMessage(Tr.T("A free credit line needs an amount above zero."));
            l.RuleFor(x => x.Description).NotEmpty().When(x => !x.InvoiceItemId.HasValue)
                .WithMessage(Tr.T("A free credit line needs a description.")).MaximumLength(300);
        });
    }
}

public sealed class IssueCreditNoteCommandHandler : IRequestHandler<IssueCreditNoteCommand, CreditNoteDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public IssueCreditNoteCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    {
        _db = db; _user = user; _facility = facility; _clock = clock;
    }

    public async Task<CreditNoteDto> Handle(IssueCreditNoteCommand r, CancellationToken ct)
    {
        var invoice = await _db.Invoices.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == r.InvoiceId, ct)
            ?? throw new NotFoundException(Tr.T("Invoice not found."));
        if (await CreditNoteData.BlockedReasonAsync(_db, invoice, ct) is { } blocked) throw new InvalidOperationException(blocked);

        var credited = await CreditNoteData.CreditedQuantitiesAsync(_db, invoice.Id, ct);
        var items = invoice.Items.Where(i => !i.IsDeleted).ToDictionary(i => i.Id);
        var lines = new List<CreditNoteLine>();

        if (r.FullCredit)
        {
            foreach (var item in items.Values.OrderBy(i => i.Id))
            {
                var remaining = item.Quantity - credited.GetValueOrDefault(item.Id);
                if (remaining > 0) lines.Add(Line(item, remaining));
            }
            // Whatever the invoice still shows beyond its lines (earlier free credits, rounding) is settled by one adjusting line.
            var diff = invoice.TotalAmount - lines.Sum(l => l.LineTotal);
            if (diff != 0) lines.Add(new CreditNoteLine { Description = Tr.T("Adjustment"), Quantity = 1, UnitPrice = diff, LineTotal = diff });
        }
        else
        {
            foreach (var input in r.Lines!)
            {
                if (input.InvoiceItemId is int itemId)
                {
                    if (!items.TryGetValue(itemId, out var item)) throw new InvalidOperationException(Tr.T("The line does not belong to this invoice."));
                    var remaining = item.Quantity - credited.GetValueOrDefault(item.Id) - lines.Where(l => l.InvoiceItemId == itemId).Sum(l => l.Quantity);
                    var qty = input.Quantity ?? remaining;
                    if (qty > remaining)
                        throw new InvalidOperationException(Tr.F("Only {0} of \"{1}\" can still be credited.", remaining.ToString("0.##"), item.Description));
                    lines.Add(Line(item, qty));
                }
                else
                {
                    var amount = Math.Round(input.Amount!.Value, 2);
                    lines.Add(new CreditNoteLine { Description = input.Description!.Trim(), Quantity = 1, UnitPrice = amount, LineTotal = amount });
                }
            }
        }

        var total = lines.Sum(l => l.LineTotal);
        if (total <= 0) throw new InvalidOperationException(Tr.T("Nothing is left to credit on this invoice."));
        if (total > invoice.TotalAmount)
            throw new InvalidOperationException(Tr.F("The credit ({0}) is larger than the invoice amount ({1}).", total.ToString("0.00"), invoice.TotalAmount.ToString("0.00")));

        var newTotal = invoice.TotalAmount - total;
        var refund = Math.Max(0, invoice.PaidAmount - newTotal);
        var method = HrmsH.Application.Billing.Payments.PaymentRules.Method(r.RefundMethod);

        var note = new CreditNote
        {
            Number = "NK-PENDING", InvoiceId = invoice.Id, PatientId = invoice.PatientId,
            FacilityId = _facility.ActiveFacilityId ?? invoice.FacilityId,
            IssuedAt = _clock.UtcNow, IssuedByName = _user.UserName, Reason = r.Reason.Trim(),
            Amount = total, RefundAmount = refund, RefundMethod = refund > 0 ? method : null, Lines = lines
        };
        _db.CreditNotes.Add(note);

        invoice.TotalAmount = newTotal;
        invoice.CreditedAmount += total;
        if (refund > 0)
        {
            await HrmsH.Application.Billing.Payments.PaymentRules.EnsureOpenDayAsync(_db, _clock.UtcNow, note.FacilityId, _clock, ct);
            var payment = new Payment
            {
                FacilityId = note.FacilityId, InvoiceId = invoice.Id, PaymentDate = _clock.UtcNow, Amount = -refund, Method = method,
                CashRegisterSessionId = await HrmsH.Application.Billing.Payments.PaymentRules.SessionForAsync(_db, _user.UserId, method, ct)
            };
            _db.Payments.Add(payment);
            invoice.PaidAmount -= refund;
            await _db.SaveChangesAsync(ct);
            note.RefundPaymentId = payment.Id;
        }
        invoice.Status = newTotal <= 0 ? InvoiceStatus.Cancelled
            : invoice.PaidAmount >= newTotal ? InvoiceStatus.Paid
            : invoice.PaidAmount > 0 ? InvoiceStatus.PartiallyPaid
            : InvoiceStatus.Unpaid;
        if (invoice.Status == InvoiceStatus.Cancelled) await ReleaseAsync(invoice, ct);
        await _db.SaveChangesAsync(ct);

        note.Number = $"NK-{TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).Year}-{note.Id:D5}";
        if (note.RefundPaymentId is int pid && await _db.Payments.FirstOrDefaultAsync(p => p.Id == pid, ct) is { } refundPayment)
            refundPayment.Reference = note.Number;
        await _db.SaveChangesAsync(ct);
        return CreditNoteData.ToDto(note, invoice.InvoiceNumber);
    }

    /// <summary>
    /// A cancelled invoice bills nothing any more: its visit services and laboratory tests can be invoiced again and the doctors'
    /// shares are taken back. Medicines are not released: they left the stock and come back through a pharmacy return.
    /// </summary>
    private async Task ReleaseAsync(Invoice invoice, CancellationToken ct)
    {
        var serviceIds = invoice.Items.Where(i => i.VisitServiceId != null).Select(i => i.VisitServiceId!.Value).ToList();
        foreach (var s in await _db.VisitServices.Where(s => serviceIds.Contains(s.Id)).ToListAsync(ct))
            s.IsBilled = false;

        var labLines = invoice.Items.Where(i => i.LaboratoryOrderItemId != null).ToList();
        var labIds = labLines.Select(i => i.LaboratoryOrderItemId!.Value).ToList();
        foreach (var l in await _db.LaboratoryOrderItems.Include(l => l.LaboratoryOrder).Where(l => labIds.Contains(l.Id)).ToListAsync(ct))
        {
            l.IsBilled = false;
            l.BilledAt = null;
            var order = l.LaboratoryOrder;
            order.IsPaid = false;
            order.PaidAt = null;
            order.PaymentMethod = null;
            if (order.Status == LaboratoryOrderStatus.Paid) order.Status = LaboratoryOrderStatus.Ordered;
        }
        // A test may be on one invoice line only, so the cancelled line lets go of it (its text stays).
        foreach (var line in labLines) line.LaboratoryOrderItemId = null;

        _db.DoctorRevenueShares.RemoveRange(await _db.DoctorRevenueShares.Where(s => s.InvoiceId == invoice.Id).ToListAsync(ct));
    }

    private static CreditNoteLine Line(InvoiceItem item, decimal qty)
    {
        // A partly credited line keeps its own unit price; a full line uses its exact total so rounding never leaves cents behind.
        var lineTotal = qty == item.Quantity ? item.LineTotal : Math.Round(item.UnitPrice * qty, 2);
        return new CreditNoteLine { InvoiceItemId = item.Id, Description = item.Description, Quantity = qty, UnitPrice = item.UnitPrice, LineTotal = lineTotal };
    }
}

// ───────────────────────────── PDF ─────────────────────────────

public sealed record CreditNotePrintModel(
    DocumentHeader Header, DocumentPatient Patient, string Number, DateTime IssuedAt, string InvoiceNumber, DateTime InvoiceDate, string Reason,
    IReadOnlyList<InvoicePrintLine> Lines, decimal Amount, decimal RefundAmount, string? RefundMethod, decimal InvoiceTotalAfter,
    DateTime PrintedAt, string? PrintedBy);

public interface ICreditNoteRenderer
{
    byte[] RenderCreditNote(CreditNotePrintModel model);
}

public sealed record GetCreditNotePdfQuery(int CreditNoteId) : IRequest<PdfDocumentResult>;

public sealed class GetCreditNotePdfQueryHandler : IRequestHandler<GetCreditNotePdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly ICreditNoteRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetCreditNotePdfQueryHandler(IHrmsDbContext db, ICreditNoteRenderer renderer, ICurrentUserService user, IDateTime clock)
    {
        _db = db; _renderer = renderer; _user = user; _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetCreditNotePdfQuery r, CancellationToken ct)
    {
        var note = await _db.CreditNotes.AsNoTracking().Include(n => n.Lines).FirstOrDefaultAsync(n => n.Id == r.CreditNoteId, ct)
            ?? throw new NotFoundException(Tr.T("Credit note not found."));
        var invoice = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == note.InvoiceId, ct)
            ?? throw new NotFoundException(Tr.T("Credit note not found."));   // hospital filter on invoices
        var p = await _db.Patients.AsNoTracking().Where(x => x.Id == note.PatientId)
            .Select(x => new { x.FullName, x.MedicalRecordNumber, x.Phone, x.DateOfBirth, x.HospitalId }).FirstAsync(ct);
        var facilityName = note.FacilityId is int f ? await _db.Facilities.Where(x => x.Id == f).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;
        var header = await DocumentBranding.LoadAsync(_db, p.HospitalId, facilityName, ct);
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _clock.LocalTimeZone);

        var model = new CreditNotePrintModel(
            header, new DocumentPatient(p.FullName, p.MedicalRecordNumber, p.Phone, p.DateOfBirth), note.Number, Local(note.IssuedAt),
            invoice.InvoiceNumber, Local(invoice.InvoiceDate), note.Reason,
            note.Lines.OrderBy(l => l.Id).Select(l => new InvoicePrintLine(l.Description, l.Quantity, l.UnitPrice, l.LineTotal)).ToList(),
            note.Amount, note.RefundAmount, note.RefundMethod, invoice.TotalAmount, Local(_clock.UtcNow), _user.UserName);
        return new PdfDocumentResult($"{note.Number}.pdf", _renderer.RenderCreditNote(model));
    }
}
