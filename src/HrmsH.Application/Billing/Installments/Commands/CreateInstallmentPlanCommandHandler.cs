using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Installments.Dtos;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Installments.Commands;

public sealed class CreateInstallmentPlanCommandHandler : IRequestHandler<CreateInstallmentPlanCommand, InstallmentPlanDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facilityContext;

    public CreateInstallmentPlanCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext)
    {
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<InstallmentPlanDto> Handle(CreateInstallmentPlanCommand request, CancellationToken cancellationToken)
    {
        var invoice = await _db.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.InvoiceId, cancellationToken);
        if (invoice is null)
            throw new NotFoundException("Invoice not found.");

        if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.Cancelled)
            throw new InvalidOperationException("Installments are possible only on an issued invoice.");
        if (await _db.InvoiceDiscounts.AnyAsync(d => d.InvoiceId == invoice.Id && d.Status == DiscountStatus.Pending, cancellationToken))
            throw new InvalidOperationException("A discount on this invoice is waiting for approval; decide it before making installments.");
        if (await _db.InstallmentPlans.AnyAsync(p => p.InvoiceId == invoice.Id && p.Status == InstallmentPlanStatus.Active, cancellationToken))
            throw new InvalidOperationException("The invoice already has an active installment plan.");

        // Installments only cover what the patient owes; the insurer's share is settled through the claim.
        var patientPaid = await HrmsH.Application.Insurance.InsuranceMath.PatientPaidAsync(_db, invoice.Id, cancellationToken);
        var remaining = Math.Min(invoice.TotalAmount - invoice.PaidAmount, invoice.PatientAmount - patientPaid);
        if (remaining <= 0)
            throw new InvalidOperationException("The patient's share of this invoice is already paid.");

        var sum = request.Items.Sum(x => x.Amount);
        if (sum <= 0 || sum > remaining)
            throw new InvalidOperationException($"Installment total must be greater than 0 and cannot exceed the patient's remaining amount ({remaining:0.00}).");

        var plan = new InstallmentPlan
        {
            FacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId ?? invoice.FacilityId,
            InvoiceId = invoice.Id,
            PatientId = invoice.PatientId,
            StartDate = (request.StartDate ?? DateTime.UtcNow).Date,
            TotalAmount = sum,
            Status = InstallmentPlanStatus.Active
        };

        foreach (var item in request.Items.OrderBy(x => x.DueDate))
        {
            plan.Items.Add(new InstallmentItem
            {
                FacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId ?? invoice.FacilityId,
                DueDate = item.DueDate.Date,
                Amount = item.Amount,
                PaidAmount = 0,
                Status = InstallmentItemStatus.Pending
            });
        }

        _db.InstallmentPlans.Add(plan);
        await _db.SaveChangesAsync(cancellationToken);

        return new InstallmentPlanDto
        {
            Id = plan.Id,
            InvoiceId = plan.InvoiceId,
            PatientId = plan.PatientId,
            StartDate = plan.StartDate,
            TotalAmount = plan.TotalAmount,
            Status = plan.Status,
            Items = plan.Items.Select(i => new InstallmentItemDto
            {
                Id = i.Id,
                DueDate = i.DueDate,
                Amount = i.Amount,
                PaidAmount = i.PaidAmount,
                RemainingAmount = i.Amount - i.PaidAmount,
                Status = i.Status
            }).ToList()
        };
    }
}
