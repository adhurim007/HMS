using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Invoices.Dtos;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Insurance;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Payments.Commands;

public sealed class AddPaymentCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentUserService currentUser, IDateTime clock)
    : IRequestHandler<AddPaymentCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(AddPaymentCommand request, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(x => x.Id == request.InvoiceId, cancellationToken)
                      ?? throw new NotFoundException("Invoice not found.");
        await PaymentRules.EnsureMayHandleAsync(db, currentUser, invoice.Id, cancellationToken);
        if (PaymentRules.CannotPay(invoice) is { } why)
            throw new InvalidOperationException(why);

        // With insurance applied the patient only owes their share; the insurer pays its part through the claim.
        var outstanding = await PaymentRules.OutstandingAsync(db, invoice, cancellationToken);
        if (outstanding <= 0)
            throw new InvalidOperationException("The patient's share of this invoice is already paid; the rest is claimed from the insurer.");
        if (request.Amount > outstanding)
            throw new InvalidOperationException(
                $"Payment amount {request.Amount:0.00} exceeds the outstanding balance {outstanding:0.00}.");

        var method = PaymentRules.Method(request.Method);
        var paymentDate = PaymentRules.ResolveDate(request.PaymentDate, invoice, clock);
        var facilityId = request.FacilityId ?? facilityContext.ActiveFacilityId ?? invoice.FacilityId;
        await PaymentRules.EnsureOpenDayAsync(db, paymentDate, facilityId, clock, cancellationToken);

        var payment = new Payment
        {
            FacilityId = facilityId,
            InvoiceId = request.InvoiceId,
            PaymentDate = paymentDate,
            Amount = request.Amount,
            Method = method,
            Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim(),
            CashRegisterSessionId = await PaymentRules.SessionForAsync(db, currentUser.UserId, method, cancellationToken)
        };
        db.Payments.Add(payment);
        invoice.PaidAmount += request.Amount;
        InsuranceMath.RefreshStatus(invoice);

        // A payment on an invoice in installments settles the oldest installments.
        var plan = await db.InstallmentPlans.Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.InvoiceId == invoice.Id && p.Status == InstallmentPlanStatus.Active, cancellationToken);
        if (plan is not null)
            InstallmentAllocation.Apply(plan, request.Amount);

        await db.SaveChangesAsync(cancellationToken);
        await PaymentRules.SyncLaboratoryAsync(db, invoice.Id, method, clock, cancellationToken);
        return payment.ToDto();
    }
}
