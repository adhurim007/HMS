using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Invoices.Dtos;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Invoices.Commands;

/// <summary>
/// Creates a patient invoice from unbilled visit services, unbilled laboratory items,
/// catalogue services and free-text lines.
/// Prices for visit services, lab items and catalogue services always come from the server,
/// never from the client. Product (medicine) lines must go through the pharmacy sale flow,
/// which allocates stock.
/// Runs inside the TransactionBehavior transaction, so it is all-or-nothing.
/// </summary>
public sealed class CreateInvoiceCommandHandler : IRequestHandler<CreateInvoiceCommand, InvoiceDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facilityContext;
    private readonly IDateTime _clock;

    public CreateInvoiceCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, IDateTime clock)
    {
        _db = db;
        _facilityContext = facilityContext;
        _clock = clock;
    }

    public async Task<InvoiceDto> Handle(CreateInvoiceCommand request, CancellationToken cancellationToken)
    {
        var patientExists = await _db.Patients.AnyAsync(x => x.Id == request.PatientId, cancellationToken);
        if (!patientExists)
            throw new NotFoundException("Patient not found.");

        if (request.Items.Any(i => i.ProductId > 0 && !(i.VisitServiceId > 0) && !(i.LaboratoryOrderItemId > 0)))
            throw new InvalidOperationException("Medicines must be invoiced through a pharmacy sale so stock is deducted.");

        var now = _clock.UtcNow;

        // Load every referenced row in one query per type (avoids N+1).
        var visitServiceIds = request.Items.Where(i => i.VisitServiceId > 0).Select(i => i.VisitServiceId!.Value).Distinct().ToList();
        var labItemIds = request.Items.Where(i => i.LaboratoryOrderItemId > 0).Select(i => i.LaboratoryOrderItemId!.Value).Distinct().ToList();
        var catalogueIds = request.Items
            .Where(i => !(i.VisitServiceId > 0) && !(i.LaboratoryOrderItemId > 0) && i.ServiceItemId > 0)
            .Select(i => i.ServiceItemId!.Value)
            .Distinct()
            .ToList();

        var visitServices = await _db.VisitServices
            .Include(x => x.Visit)
            .Where(x => visitServiceIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var labItems = await _db.LaboratoryOrderItems
            .Include(x => x.LaboratoryOrder)
            .Include(x => x.DiagnosticTest)
            .Where(x => labItemIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var serviceItemIds = catalogueIds.Concat(visitServices.Values.Select(v => v.ServiceItemId)).Distinct().ToList();
        var serviceItems = await _db.ServiceItems
            .AsNoTracking()
            .Where(x => serviceItemIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var invoice = new Invoice
        {
            InvoiceNumber = "INV-TMP-" + Guid.NewGuid().ToString("N")[..8],
            FacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId,
            PatientId = request.PatientId,
            InvoiceDate = request.InvoiceDate ?? now,
            Status = InvoiceStatus.Unpaid
        };

        // Revenue attributable to each doctor visit on this invoice (visit-service lines only).
        var visitRevenue = new Dictionary<int, decimal>();

        foreach (var line in request.Items)
        {
            var item = new InvoiceItem();

            if (line.VisitServiceId is int vsId and > 0)
            {
                if (!visitServices.TryGetValue(vsId, out var vs) || vs.IsBilled || vs.Visit.PatientId != request.PatientId)
                    throw new NotFoundException($"Unbilled visit service {vsId} not found or already billed.");

                item.VisitServiceId = vs.Id;
                item.ServiceItemId = vs.ServiceItemId;
                item.Description = serviceItems.TryGetValue(vs.ServiceItemId, out var si) ? si.Name : "Service";
                item.UnitPrice = vs.UnitPrice;
                item.Quantity = vs.Quantity;
                vs.IsBilled = true;

                if (vs.Visit.DoctorId.HasValue)
                {
                    visitRevenue[vs.VisitId] = visitRevenue.GetValueOrDefault(vs.VisitId) + vs.UnitPrice * vs.Quantity;
                }
            }
            else if (line.LaboratoryOrderItemId is int labId and > 0)
            {
                if (!labItems.TryGetValue(labId, out var loi) || loi.IsBilled || loi.LaboratoryOrder.PatientId != request.PatientId)
                    throw new NotFoundException($"Unbilled laboratory item {labId} not found or already billed.");

                item.LaboratoryOrderItemId = loi.Id;
                item.Description = loi.DiagnosticTest.Name;
                item.UnitPrice = loi.Price;
                item.Quantity = 1;
                loi.IsBilled = true;
                loi.BilledAt = now;
            }
            else if (line.ServiceItemId is int serviceItemId and > 0)
            {
                if (!serviceItems.TryGetValue(serviceItemId, out var service) || !service.IsActive)
                    throw new NotFoundException($"Service {serviceItemId} not found or inactive.");

                item.ServiceItemId = service.Id;
                item.Description = string.IsNullOrWhiteSpace(line.Description) ? service.Name : line.Description.Trim();
                item.UnitPrice = service.Price; // catalogue price is authoritative
                item.Quantity = line.Quantity;
            }
            else
            {
                // Free-text line (e.g. a one-off fee); price as entered.
                item.Description = line.Description.Trim();
                item.UnitPrice = line.UnitPrice;
                item.Quantity = line.Quantity;
            }

            item.LineTotal = Math.Round(item.UnitPrice * item.Quantity, 2);
            invoice.Items.Add(item);
        }

        invoice.TotalAmount = invoice.Items.Sum(i => i.LineTotal);
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync(cancellationToken);

        invoice.InvoiceNumber = "INV-" + invoice.Id.ToString("D6");

        await AddDoctorRevenueSharesAsync(invoice, visitRevenue, visitServices.Values.Select(v => v.Visit), cancellationToken);
        // "Invoice issued" goes out only when the hospital has switched that notification on.
        await HrmsH.Application.Messaging.PatientNotifications.QueueAsync(_db, HrmsH.Domain.Messaging.NotificationKind.InvoiceIssued,
            invoice.PatientId, invoice.Id, new Dictionary<string, string?>
            {
                ["invoiceNumber"] = invoice.InvoiceNumber,
                ["amount"] = invoice.TotalAmount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                ["date"] = invoice.InvoiceDate.ToString("dd.MM.yyyy"),
            }, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        return new InvoiceDto
        {
            Id = invoice.Id,
            InvoiceNumber = invoice.InvoiceNumber,
            FacilityId = invoice.FacilityId,
            PatientId = invoice.PatientId,
            InvoiceDate = invoice.InvoiceDate,
            TotalAmount = invoice.TotalAmount,
            PaidAmount = invoice.PaidAmount,
            CreditedAmount = invoice.CreditedAmount,
            DiscountAmount = invoice.DiscountAmount,
            Status = invoice.Status,
            Items = invoice.Items.Select(x => new InvoiceItemDto
            {
                Id = x.Id,
                ServiceItemId = x.ServiceItemId,
                ProductId = x.ProductId,
                LaboratoryOrderItemId = x.LaboratoryOrderItemId,
                Description = x.Description,
                UnitPrice = x.UnitPrice,
                Quantity = x.Quantity,
                LineTotal = x.LineTotal,
                UnitCost = x.UnitCost,
                LineCost = x.LineCost
            }).ToList()
        };
    }

    /// <summary>
    /// For each doctor visit billed on this invoice, find the doctor's position of that visit in the day
    /// (1st, 2nd, ... visit) and apply the matching active revenue rule to that visit's service revenue.
    /// </summary>
    private async Task AddDoctorRevenueSharesAsync(
        Invoice invoice,
        Dictionary<int, decimal> visitRevenue,
        IEnumerable<Domain.Patients.Visit> visits,
        CancellationToken cancellationToken)
    {
        foreach (var visit in visits.DistinctBy(v => v.Id))
        {
            if (visit.DoctorId is not int doctorId || !visitRevenue.TryGetValue(visit.Id, out var amount) || amount <= 0)
                continue;

            var dayStart = visit.VisitDate.Date;
            var dayEnd = dayStart.AddDays(1);

            var visitNumber = await _db.Visits.CountAsync(v =>
                v.DoctorId == doctorId &&
                v.VisitDate >= dayStart && v.VisitDate < dayEnd &&
                (v.VisitDate < visit.VisitDate || (v.VisitDate == visit.VisitDate && v.Id <= visit.Id)),
                cancellationToken);

            var rule = await _db.DoctorRevenueRules
                .AsNoTracking()
                .Where(x => x.DoctorId == doctorId && x.IsActive)
                .Where(x => x.ValidFrom == null || x.ValidFrom <= dayStart)
                .Where(x => x.ValidTo == null || x.ValidTo >= dayStart)
                .Where(x => x.MinVisitsPerDay <= visitNumber)
                .Where(x => x.MaxVisitsPerDay == null || x.MaxVisitsPerDay >= visitNumber)
                .OrderByDescending(x => x.MinVisitsPerDay)
                .FirstOrDefaultAsync(cancellationToken);

            if (rule is null)
                continue;

            var doctorAmount = Math.Round(amount * rule.DoctorSharePercent / 100m, 2);
            _db.DoctorRevenueShares.Add(new DoctorRevenueShare
            {
                DoctorId = doctorId,
                InvoiceId = invoice.Id,
                VisitId = visit.Id,
                Date = dayStart,
                TotalAmount = amount,
                DoctorAmount = doctorAmount,
                HospitalAmount = amount - doctorAmount,
            });
        }
    }
}
