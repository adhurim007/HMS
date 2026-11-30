using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Invoices.Dtos;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Payments.Commands;

public sealed class AddPaymentCommandHandler : IRequestHandler<AddPaymentCommand, PaymentDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facilityContext;
    private readonly ICurrentUserService _currentUser;

    public AddPaymentCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentUserService currentUser)
    {
        _db = db;
        _facilityContext = facilityContext;
        _currentUser = currentUser;
    }

    public async Task<PaymentDto> Handle(AddPaymentCommand request, CancellationToken cancellationToken)
    {
        var invoice = await _db.Invoices.FirstOrDefaultAsync(x => x.Id == request.InvoiceId, cancellationToken);
        if (invoice is null)
            throw new NotFoundException("Invoice not found.");
        if (invoice.Status == InvoiceStatus.Cancelled)
            throw new InvalidOperationException("Cannot add payment to a cancelled invoice.");
        if (invoice.PaidAmount >= invoice.TotalAmount)
            throw new InvalidOperationException("Invoice is already fully paid.");

        // With insurance applied the patient only owes their share; the insurer pays its part through the claim.
        var patientPaid = await HrmsH.Application.Insurance.InsuranceMath.PatientPaidAsync(_db, invoice.Id, cancellationToken);
        var outstanding = Math.Min(invoice.TotalAmount - invoice.PaidAmount, invoice.PatientAmount - patientPaid);
        if (outstanding <= 0)
            throw new InvalidOperationException("The patient's share of this invoice is already paid; the rest is claimed from the insurer.");
        if (request.Amount > outstanding)
            throw new InvalidOperationException(
                $"Payment amount {request.Amount:0.00} exceeds the outstanding balance {outstanding:0.00}.");

        var paymentDate = request.PaymentDate ?? DateTime.UtcNow;
        var payment = new Payment
        {
            FacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId ?? invoice.FacilityId,
            InvoiceId = request.InvoiceId,
            PaymentDate = paymentDate,
            Amount = request.Amount,
            Method = request.Method,
            Reference = request.Reference,
            CashRegisterSessionId = await CashRegisterCalculator.FindOpenSessionIdAsync(_db, _currentUser.UserId, cancellationToken)
        };
        _db.Payments.Add(payment);
        invoice.PaidAmount += request.Amount;
        invoice.Status = invoice.PaidAmount >= invoice.TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid;
        await _db.SaveChangesAsync(cancellationToken);

        return new PaymentDto
        {
            Id = payment.Id,
            FacilityId = payment.FacilityId,
            InvoiceId = payment.InvoiceId,
            InstallmentItemId = payment.InstallmentItemId,
            PaymentDate = payment.PaymentDate,
            Amount = payment.Amount,
            Method = payment.Method,
            Reference = payment.Reference
        };
    }
}
