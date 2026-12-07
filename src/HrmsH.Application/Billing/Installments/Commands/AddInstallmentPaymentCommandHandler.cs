using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Invoices.Dtos;
using HrmsH.Application.Billing.Payments;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Insurance;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Installments.Commands;

public sealed class AddInstallmentPaymentCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentUserService currentUser, IDateTime clock)
    : IRequestHandler<AddInstallmentPaymentCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(AddInstallmentPaymentCommand request, CancellationToken cancellationToken)
    {
        var plan = await db.InstallmentPlans.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Items.Any(i => i.Id == request.InstallmentItemId), cancellationToken);
        var item = plan?.Items.FirstOrDefault(i => i.Id == request.InstallmentItemId);
        if (plan is null || item is null)
            throw new NotFoundException("Installment item not found.");
        if (plan.Status == InstallmentPlanStatus.Cancelled)
            throw new InvalidOperationException("The installment plan is cancelled; record the payment on the invoice.");
        if (item.PaidAmount >= item.Amount)
            throw new InvalidOperationException("Installment item is already fully paid.");

        var invoice = await db.Invoices.FirstOrDefaultAsync(x => x.Id == plan.InvoiceId, cancellationToken)
                      ?? throw new NotFoundException("Invoice not found.");
        if (PaymentRules.CannotPay(invoice) is { } why)
            throw new InvalidOperationException(why);

        if (request.Amount > item.Amount - item.PaidAmount)
            throw new InvalidOperationException("Payment amount cannot exceed installment remaining amount.");
        var outstanding = await PaymentRules.OutstandingAsync(db, invoice, cancellationToken);
        if (request.Amount > outstanding)
            throw new InvalidOperationException($"Payment amount cannot exceed the patient's remaining amount ({outstanding:0.00}).");

        var method = PaymentRules.Method(request.Method);
        var paymentDate = PaymentRules.ResolveDate(request.PaymentDate, invoice, clock);
        var facilityId = request.FacilityId ?? facilityContext.ActiveFacilityId ?? invoice.FacilityId ?? item.FacilityId;
        await PaymentRules.EnsureOpenDayAsync(db, paymentDate, facilityId, clock, cancellationToken);

        var payment = new Payment
        {
            FacilityId = facilityId,
            InvoiceId = invoice.Id,
            InstallmentItemId = item.Id,
            PaymentDate = paymentDate,
            Amount = request.Amount,
            Method = method,
            Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim(),
            CashRegisterSessionId = await PaymentRules.SessionForAsync(db, currentUser.UserId, method, cancellationToken)
        };
        db.Payments.Add(payment);

        item.PaidAmount += request.Amount;
        InstallmentAllocation.Refresh(plan);
        invoice.PaidAmount += request.Amount;
        InsuranceMath.RefreshStatus(invoice);

        await db.SaveChangesAsync(cancellationToken);
        await PaymentRules.SyncLaboratoryAsync(db, invoice.Id, method, clock, cancellationToken);
        return payment.ToDto();
    }
}
