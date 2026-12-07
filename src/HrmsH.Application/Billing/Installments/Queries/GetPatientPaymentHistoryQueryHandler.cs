using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Installments.Dtos;
using HrmsH.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Installments.Queries;

public sealed class GetPatientPaymentHistoryQueryHandler : IRequestHandler<GetPatientPaymentHistoryQuery, PatientPaymentHistoryDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facilityContext;

    public GetPatientPaymentHistoryQueryHandler(IHrmsDbContext db, IFacilityContextService facilityContext)
    {
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<PatientPaymentHistoryDto> Handle(GetPatientPaymentHistoryQuery request, CancellationToken cancellationToken)
    {
        var effectiveFacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId;
        var plans = await _db.InstallmentPlans
            .AsNoTracking()
            .Include(x => x.Items)
            .Where(x => x.PatientId == request.PatientId)
            .Where(x => !effectiveFacilityId.HasValue || x.FacilityId == effectiveFacilityId.Value)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var payments = await _db.Payments
            .AsNoTracking()
            .Join(_db.Invoices.AsNoTracking(),
                p => p.InvoiceId,
                i => i.Id,
                (p, i) => new { p, i })
            .Where(x => x.i.PatientId == request.PatientId)
            .Where(x => !effectiveFacilityId.HasValue || x.p.FacilityId == effectiveFacilityId.Value)
            .OrderByDescending(x => x.p.PaymentDate)
            .Select(x => new PaymentHistoryRowDto
            {
                PaymentId = x.p.Id,
                InvoiceId = x.i.Id,
                InvoiceNumber = x.i.InvoiceNumber,
                InstallmentItemId = x.p.InstallmentItemId,
                PaymentDate = DateTime.SpecifyKind(x.p.PaymentDate, DateTimeKind.Utc),
                Amount = x.p.Amount,
                Method = x.p.Method,
                Reference = x.p.Reference
            })
            .ToListAsync(cancellationToken);

        return new PatientPaymentHistoryDto
        {
            PatientId = request.PatientId,
            InstallmentPlans = plans.Select(x => new InstallmentPlanDto
            {
                Id = x.Id,
                InvoiceId = x.InvoiceId,
                PatientId = x.PatientId,
                StartDate = x.StartDate,
                TotalAmount = x.TotalAmount,
                Status = x.Status,
                Items = x.Items.OrderBy(i => i.DueDate).Select(i => new InstallmentItemDto
                {
                    Id = i.Id,
                    DueDate = i.DueDate,
                    Amount = i.Amount,
                    PaidAmount = i.PaidAmount,
                    RemainingAmount = i.Amount - i.PaidAmount,
                    Status = i.Status
                }).ToList()
            }).ToList(),
            Payments = payments
        };
    }
}
