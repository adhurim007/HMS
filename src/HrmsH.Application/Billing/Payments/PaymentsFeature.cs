using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Invoices.Dtos;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Insurance;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Payments;

// ───────────────────────────── payments of one invoice ─────────────────────────────

public sealed record InvoicePaymentDto(
    int Id, DateTime PaymentDate, decimal Amount, string? Method, string? Reference, bool FromInsurer, bool IsRefund,
    int? ReversesPaymentId, string? ReversalReason, bool IsReversed, string? RecordedBy, bool CanReverse);

/// <param name="Outstanding">What the patient still owes on the invoice.</param>
/// <param name="BlockedReason">Why no payment can be taken (null when it can).</param>
/// <param name="HasOpenShift">The signed-in user has a cash shift open, so cash can be taken.</param>
public sealed record InvoicePaymentsDto(
    int InvoiceId, DateTime InvoiceDate, decimal TotalAmount, decimal PaidAmount, decimal Outstanding, string? BlockedReason,
    bool HasOpenShift, int? ActivePlanId, IReadOnlyList<InvoicePaymentDto> Payments);

public sealed record GetInvoicePaymentsQuery(int InvoiceId) : IRequest<InvoicePaymentsDto>;

public sealed class GetInvoicePaymentsQueryHandler(IHrmsDbContext db, ICurrentUserService user) : IRequestHandler<GetInvoicePaymentsQuery, InvoicePaymentsDto>
{
    public async Task<InvoicePaymentsDto> Handle(GetInvoicePaymentsQuery r, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == r.InvoiceId, ct)
                      ?? throw new NotFoundException("Invoice not found.");
        await PaymentRules.EnsureMayHandleAsync(db, user, invoice.Id, ct);
        var payments = await db.Payments.AsNoTracking().Include(p => p.CashRegisterSession).Where(p => p.InvoiceId == invoice.Id)
            .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id).ToListAsync(ct);
        var reversed = payments.Where(p => p.ReversesPaymentId != null).Select(p => p.ReversesPaymentId!.Value).ToHashSet();
        var session = await CashRegisterCalculator.FindOpenSessionIdAsync(db, user.UserId, ct);
        var planId = await db.InstallmentPlans.Where(p => p.InvoiceId == invoice.Id && p.Status == InstallmentPlanStatus.Active)
            .Select(p => (int?)p.Id).FirstOrDefaultAsync(ct);
        var outstanding = await PaymentRules.OutstandingAsync(db, invoice, ct);
        var blocked = PaymentRules.CannotPay(invoice)
                      ?? (outstanding <= 0 ? "The patient's share of this invoice is already paid; the rest is claimed from the insurer." : null);

        return new InvoicePaymentsDto(
            invoice.Id, invoice.InvoiceDate, invoice.TotalAmount, invoice.PaidAmount, outstanding, blocked is null ? null : Tr.T(blocked),
            session is not null, planId,
            payments.Select(p => new InvoicePaymentDto(
                p.Id, DateTime.SpecifyKind(p.PaymentDate, DateTimeKind.Utc), p.Amount, p.Method, p.Reference, p.InsuranceClaimId is not null, p.Amount < 0 && p.ReversesPaymentId is null,
                p.ReversesPaymentId, p.ReversalReason, reversed.Contains(p.Id), p.CashRegisterSession?.OpenedByName,
                p.Amount > 0 && p.InsuranceClaimId is null && !reversed.Contains(p.Id) && invoice.Status != InvoiceStatus.Cancelled
                && p.Amount <= invoice.PaidAmount && ReversePaymentCommandHandler.MayReverse(user, p, session))).ToList());
    }
}

// ───────────────────────────── reversal ─────────────────────────────

/// <summary>
/// Takes back a payment recorded by mistake. The original stays; an equal negative payment is booked now, in the user's shift,
/// and the invoice (and its installments) owe the money again.
/// </summary>
public sealed record ReversePaymentCommand(int PaymentId, string Reason) : IRequest<PaymentDto>;

public sealed class ReversePaymentCommandValidator : AbstractValidator<ReversePaymentCommand>
{
    public ReversePaymentCommandValidator()
    {
        RuleFor(x => x.PaymentId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Write why the payment is reversed.").MaximumLength(300);
    }
}

public sealed class ReversePaymentCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    : IRequestHandler<ReversePaymentCommand, PaymentDto>
{
    /// <summary>Finance and management reverse any payment; the cashier only those of their own open shift.</summary>
    public static bool MayReverse(ICurrentUserService user, Payment p, int? openSessionId) =>
        user.IsSuperAdmin || user.IsHospitalAdmin || user.IsInRole(SystemRoles.HospitalAdmin) || user.IsInRole(SystemRoles.Finance)
        || user.IsInRole(SystemRoles.Manager) || (openSessionId is not null && p.CashRegisterSessionId == openSessionId);

    public async Task<PaymentDto> Handle(ReversePaymentCommand r, CancellationToken ct)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == r.PaymentId, ct) ?? throw new NotFoundException("Payment not found.");
        // Through the invoice, so the hospital filter applies.
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == payment.InvoiceId, ct) ?? throw new NotFoundException("Payment not found.");
        await PaymentRules.EnsureMayHandleAsync(db, user, invoice.Id, ct);

        if (payment.InsuranceClaimId is not null) throw new InvalidOperationException("Payments from an insurer are corrected through the claim.");
        if (payment.Amount <= 0) throw new InvalidOperationException("A refund or a reversal cannot be reversed.");
        if (await db.Payments.AnyAsync(p => p.ReversesPaymentId == payment.Id, ct)) throw new InvalidOperationException("This payment was already reversed.");
        if (invoice.Status == InvoiceStatus.Cancelled) throw new InvalidOperationException("The invoice is cancelled.");
        if (payment.Amount > invoice.PaidAmount)
            throw new InvalidOperationException("Part of this payment was already returned to the patient with a credit note.");

        var openSession = await CashRegisterCalculator.FindOpenSessionIdAsync(db, user.UserId, ct);
        if (!MayReverse(user, payment, openSession))
            throw new ForbiddenAccessException("You can reverse only payments of your own open shift; ask finance or a manager.");

        var now = clock.UtcNow;
        await PaymentRules.EnsureOpenDayAsync(db, now, payment.FacilityId, clock, ct);
        var method = string.IsNullOrWhiteSpace(payment.Method) ? CashRegisterCalculator.CashMethod : payment.Method.Trim();

        var reversal = new Payment
        {
            FacilityId = payment.FacilityId, InvoiceId = invoice.Id, InstallmentItemId = payment.InstallmentItemId,
            PaymentDate = now, Amount = -payment.Amount, Method = method, Reference = Tr.F("Reversal of payment {0}", payment.Id),
            ReversesPaymentId = payment.Id, ReversalReason = r.Reason.Trim(),
            CashRegisterSessionId = await PaymentRules.SessionForAsync(db, user.UserId, method, ct)
        };
        db.Payments.Add(reversal);
        invoice.PaidAmount -= payment.Amount;
        InsuranceMath.RefreshStatus(invoice);

        await RevertInstallmentsAsync(payment, ct);
        await db.SaveChangesAsync(ct);
        await PaymentRules.SyncLaboratoryAsync(db, invoice.Id, null, clock, ct);
        return reversal.ToDto();
    }

    private async Task RevertInstallmentsAsync(Payment payment, CancellationToken ct)
    {
        if (payment.InstallmentItemId is int itemId)
        {
            var own = await db.InstallmentPlans.Include(p => p.Items).FirstOrDefaultAsync(p => p.Items.Any(i => i.Id == itemId), ct);
            if (own is not null) InstallmentAllocation.Revert(own, payment.Amount, itemId);
            return;
        }

        // An ordinary payment counted towards the plan only if the plan existed when it was taken.
        var plan = await db.InstallmentPlans.Include(p => p.Items)
            .Where(p => p.InvoiceId == payment.InvoiceId && p.Status != InstallmentPlanStatus.Cancelled && p.CreatedAt <= payment.CreatedAt)
            .OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
        if (plan is null) return;
        // What stays paid since the plan began (the reversal itself is not saved yet).
        var since = await db.Payments.Where(p => p.InvoiceId == payment.InvoiceId && p.InsuranceClaimId == null && p.CreatedAt >= plan.CreatedAt && p.Id != payment.Id
                                                 && (p.ReversesPaymentId == null || db.Payments.Any(o => o.Id == p.ReversesPaymentId && o.CreatedAt >= plan.CreatedAt)))
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var excess = plan.Items.Where(i => !i.IsDeleted).Sum(i => i.PaidAmount) - since;
        if (excess > 0) InstallmentAllocation.Revert(plan, Math.Min(excess, payment.Amount), null);
    }
}

public static class PaymentMapping
{
    public static PaymentDto ToDto(this Payment p) => new()
    {
        Id = p.Id, FacilityId = p.FacilityId, InvoiceId = p.InvoiceId, InstallmentItemId = p.InstallmentItemId,
        PaymentDate = p.PaymentDate, Amount = p.Amount, Method = p.Method, Reference = p.Reference
    };
}
