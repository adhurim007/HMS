using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Expenses;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Fiscal;

// ───────────────────────────── provider ─────────────────────────────

/// <param name="PaymentId">Use as the idempotency key: asking twice for the same payment must not issue two receipts.</param>
/// <param name="TypedNumber">Number typed by staff (only for providers that do not issue it themselves).</param>
public sealed record FiscalRequest(int PaymentId, int HospitalId, string InvoiceNumber, decimal Amount, string? Method, string? CorrectsNumber, string? TypedNumber);

public sealed record FiscalResult(string FiscalNumber);

/// <summary>
/// One way of issuing fiscal receipts. To connect a fiscal device or a certified fiscal software, add a value to
/// <see cref="FiscalMode"/> and register an implementation; the pages, the records and the checks stay the same.
/// Failures are thrown as InvalidOperationException with a message for the cashier.
/// </summary>
public interface IFiscalProvider
{
    FiscalMode Mode { get; }
    Task<FiscalResult> IssueAsync(FiscalRequest request, CancellationToken ct);
}

/// <summary>The number printed by the hospital's own device, typed by the cashier.</summary>
public sealed class ManualFiscalProvider : IFiscalProvider
{
    public FiscalMode Mode => FiscalMode.Manual;

    public Task<FiscalResult> IssueAsync(FiscalRequest request, CancellationToken ct)
    {
        var number = request.TypedNumber?.Trim();
        if (string.IsNullOrEmpty(number)) throw new InvalidOperationException(Tr.T("Write the number of the fiscal receipt."));
        return Task.FromResult(new FiscalResult(number));
    }
}

// ───────────────────────────── settings ─────────────────────────────

public sealed record FiscalSettingsDto(FiscalMode Mode, DateTime? Since);

internal static class FiscalScope
{
    public static int Hospital(ICurrentUserService user) => user.HospitalId ?? throw new InvalidOperationException(Tr.T("Choose a hospital first."));

    public static async Task<FiscalSettingsDto> SettingsAsync(IHrmsDbContext db, int hospitalId, CancellationToken ct) =>
        await db.Hospitals.AsNoTracking().Where(h => h.Id == hospitalId).Select(h => new FiscalSettingsDto(h.FiscalMode, h.FiscalSince)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(Tr.T("Hospital not found."));

    /// <summary>Money from or back to patients since fiscal receipts are followed; what insurers pay is not a patient receipt.</summary>
    public static IQueryable<Payment> Payments(IHrmsDbContext db, int hospitalId, DateTime since) =>
        db.Payments.Where(p => p.InsuranceClaimId == null && p.Amount != 0 && p.PaymentDate >= since
                               && db.Patients.Any(x => x.Id == p.Invoice.PatientId && x.HospitalId == hospitalId));
}

public sealed record GetFiscalSettingsQuery : IRequest<FiscalSettingsDto>;

public sealed class GetFiscalSettingsQueryHandler(IHrmsDbContext db, ICurrentUserService user) : IRequestHandler<GetFiscalSettingsQuery, FiscalSettingsDto>
{
    public Task<FiscalSettingsDto> Handle(GetFiscalSettingsQuery r, CancellationToken ct) => FiscalScope.SettingsAsync(db, FiscalScope.Hospital(user), ct);
}

public sealed record SetFiscalModeCommand(FiscalMode Mode) : IRequest<FiscalSettingsDto>;

public sealed class SetFiscalModeCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, IEnumerable<IFiscalProvider> providers)
    : IRequestHandler<SetFiscalModeCommand, FiscalSettingsDto>
{
    public async Task<FiscalSettingsDto> Handle(SetFiscalModeCommand r, CancellationToken ct)
    {
        if (r.Mode != FiscalMode.Off && providers.All(p => p.Mode != r.Mode)) throw new InvalidOperationException(Tr.T("This way of issuing fiscal receipts is not available."));
        var id = FiscalScope.Hospital(user);
        var h = await db.Hospitals.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException(Tr.T("Hospital not found."));
        if (h.FiscalMode != r.Mode)
        {
            db.AuditLogs.Add(new AuditLog
            {
                EntityType = "Hospital", EntityId = h.Id, Action = "FiscalModeChanged", UserName = user.UserName, UserIdInt = user.UserId,
                Description = $"{h.FiscalMode} -> {r.Mode}"
            });
            // Payments taken while it was off are not asked for; a change between two active ways keeps the start.
            if (r.Mode == FiscalMode.Off) h.FiscalSince = null;
            else h.FiscalSince ??= clock.UtcNow;
            h.FiscalMode = r.Mode;
            await db.SaveChangesAsync(ct);
        }
        return new FiscalSettingsDto(h.FiscalMode, h.FiscalSince);
    }
}

// ───────────────────────────── payments and receipts ─────────────────────────────

public sealed record FiscalPaymentDto(int PaymentId, DateTime PaymentDate, string InvoiceNumber, string PatientName, decimal Amount, string? Method,
    string? FiscalNumber, string? CorrectsNumber, DateTime? IssuedAt, string? IssuedByName);

public sealed record FiscalDayDto(FiscalMode Mode, DateTime? Since, IReadOnlyList<FiscalPaymentDto> Payments, int MissingTotal);

/// <summary>Payments of one clinic day, or every payment still without a receipt (oldest first, up to 500).</summary>
public sealed record GetFiscalPaymentsQuery(DateOnly? Date, bool MissingOnly) : IRequest<FiscalDayDto>;

public sealed class GetFiscalPaymentsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    : IRequestHandler<GetFiscalPaymentsQuery, FiscalDayDto>
{
    public async Task<FiscalDayDto> Handle(GetFiscalPaymentsQuery r, CancellationToken ct)
    {
        var hospitalId = FiscalScope.Hospital(user);
        var s = await FiscalScope.SettingsAsync(db, hospitalId, ct);
        if (s.Mode == FiscalMode.Off || s.Since is not DateTime since) return new FiscalDayDto(FiscalMode.Off, null, [], 0);

        var q = FiscalScope.Payments(db, hospitalId, since).AsNoTracking();
        if (facility.ActiveFacilityId is int f) q = q.Where(p => p.FacilityId == f);
        // A payment taken back before its receipt was issued needs no receipt, and neither does its reversal.
        var missing = q.Where(p => !db.FiscalReceipts.Any(x => x.PaymentId == p.Id)
                                   && !db.Payments.Any(o => o.ReversesPaymentId == p.Id)
                                   && !(p.ReversesPaymentId != null && !db.FiscalReceipts.Any(x => x.PaymentId == p.ReversesPaymentId)));
        var missingTotal = await missing.CountAsync(ct);
        if (r.MissingOnly) q = missing;
        else
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, clock.LocalTimeZone));
            var (from, to) = DailyCloseMath.DayUtc(r.Date ?? today, clock.LocalTimeZone);
            q = q.Where(p => p.PaymentDate >= from && p.PaymentDate < to);
        }
        var rows = await q.OrderBy(p => p.PaymentDate).ThenBy(p => p.Id).Take(500)
            .Select(p => new
            {
                p.Id, p.PaymentDate, p.Invoice.InvoiceNumber, Patient = db.Patients.Where(x => x.Id == p.Invoice.PatientId).Select(x => x.FullName).FirstOrDefault(),
                p.Amount, p.Method, Receipt = db.FiscalReceipts.FirstOrDefault(x => x.PaymentId == p.Id)
            }).ToListAsync(ct);
        return new FiscalDayDto(s.Mode, s.Since, rows.Select(x => new FiscalPaymentDto(x.Id, x.PaymentDate, x.InvoiceNumber, x.Patient ?? "", x.Amount, x.Method,
            x.Receipt?.FiscalNumber, x.Receipt?.CorrectsNumber, x.Receipt?.IssuedAt, x.Receipt?.IssuedByName)).ToList(), missingTotal);
    }
}

/// <param name="CorrectionReason">Needed to change the number already recorded for the payment.</param>
public sealed record IssueFiscalReceiptCommand(int PaymentId, string? Number, string? CorrectionReason = null) : IRequest<string>;

public sealed class IssueFiscalReceiptCommandValidator : AbstractValidator<IssueFiscalReceiptCommand>
{
    public IssueFiscalReceiptCommandValidator()
    {
        RuleFor(x => x.PaymentId).GreaterThan(0);
        RuleFor(x => x.Number).MaximumLength(50).Matches(@"^[0-9A-Za-z\-/ ]*$").WithMessage("The receipt number may contain only letters, digits, dashes and slashes.");
        RuleFor(x => x.CorrectionReason).MaximumLength(300);
    }
}

public sealed class IssueFiscalReceiptCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, IEnumerable<IFiscalProvider> providers)
    : IRequestHandler<IssueFiscalReceiptCommand, string>
{
    public async Task<string> Handle(IssueFiscalReceiptCommand r, CancellationToken ct)
    {
        var hospitalId = FiscalScope.Hospital(user);
        var s = await FiscalScope.SettingsAsync(db, hospitalId, ct);
        var provider = providers.FirstOrDefault(p => p.Mode == s.Mode);
        if (provider is null || s.Since is not DateTime since) throw new InvalidOperationException(Tr.T("Fiscal receipts are not switched on for this hospital."));

        var payment = await FiscalScope.Payments(db, hospitalId, since).Include(p => p.Invoice).FirstOrDefaultAsync(p => p.Id == r.PaymentId, ct)
                      ?? throw new NotFoundException(Tr.T("Payment not found."));
        var receipt = await db.FiscalReceipts.FirstOrDefaultAsync(x => x.PaymentId == payment.Id, ct);
        // Only a typed number can be corrected; one issued by a device is what it is.
        if (receipt is not null && (receipt.Mode != FiscalMode.Manual || s.Mode != FiscalMode.Manual || string.IsNullOrWhiteSpace(r.CorrectionReason)))
            throw new InvalidOperationException(Tr.T("This payment already has a fiscal receipt; write the reason to correct its number."));

        string? corrects = null;
        if (payment.Amount < 0)
        {
            // A refund's receipt refers to the receipt of the original payment.
            corrects = await db.FiscalReceipts.Where(x => x.Payment.InvoiceId == payment.InvoiceId && x.Amount > 0
                                                          && (payment.ReversesPaymentId == null || x.PaymentId == payment.ReversesPaymentId))
                .OrderByDescending(x => x.IssuedAt).Select(x => x.FiscalNumber).FirstOrDefaultAsync(ct);
            if (corrects is null && await FiscalScope.Payments(db, hospitalId, since).AnyAsync(p => p.InvoiceId == payment.InvoiceId && p.Amount > 0, ct))
                throw new InvalidOperationException(Tr.T("First record the fiscal receipt of the original payment."));
        }

        var result = await provider.IssueAsync(new FiscalRequest(payment.Id, hospitalId, payment.Invoice.InvoiceNumber, payment.Amount, payment.Method, corrects, r.Number), ct);
        if (await db.FiscalReceipts.AnyAsync(x => x.HospitalId == hospitalId && x.FiscalNumber == result.FiscalNumber && x.PaymentId != payment.Id, ct))
            throw new InvalidOperationException(Tr.F("The fiscal receipt {0} is already recorded for another payment.", result.FiscalNumber));

        if (receipt is null)
        {
            receipt = new FiscalReceipt { HospitalId = hospitalId, PaymentId = payment.Id, Amount = payment.Amount, IssuedAt = clock.UtcNow };
            db.FiscalReceipts.Add(receipt);
        }
        else
            db.AuditLogs.Add(new AuditLog
            {
                EntityType = "FiscalReceipt", EntityId = receipt.Id, Action = "FiscalNumberCorrected", UserName = user.UserName, UserIdInt = user.UserId,
                Description = $"{receipt.FiscalNumber} -> {result.FiscalNumber}: {r.CorrectionReason!.Trim()}"
            });
        receipt.Mode = s.Mode;
        receipt.FiscalNumber = result.FiscalNumber;
        receipt.CorrectsNumber = corrects;
        receipt.IssuedByName = user.UserName;
        await db.SaveChangesAsync(ct);
        return receipt.FiscalNumber;
    }
}
