using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Expenses;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Sales.Queries;

/// <summary>The pharmacy's own invoices (every line is a product), newest first.</summary>
/// <param name="From">First clinic-local day (null = no limit).</param>
/// <param name="To">Last clinic-local day, included (null = no limit).</param>
/// <param name="Unpaid">Only sales the patient still owes money on.</param>
public sealed record GetPharmacySalesQuery(
    DateOnly? From = null,
    DateOnly? To = null,
    bool Unpaid = false,
    string? Search = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PharmacySalesDto>;

public sealed record PharmacySaleRowDto(
    int Id,
    string InvoiceNumber,
    DateTime InvoiceDate,
    int PatientId,
    string PatientName,
    string MedicalRecordNumber,
    IReadOnlyList<PharmacySaleLineDto> Lines,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal Outstanding,
    InvoiceStatus Status);

public sealed record PharmacySaleLineDto(string Name, decimal Quantity);

/// <summary>Totals cover every sale that matches the filter, not only the page.</summary>
public sealed record PharmacySalesDto(
    IReadOnlyList<PharmacySaleRowDto> Items,
    int TotalCount,
    decimal SoldTotal,
    decimal OutstandingTotal);

public sealed class GetPharmacySalesQueryHandler : IRequestHandler<GetPharmacySalesQuery, PharmacySalesDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetPharmacySalesQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<PharmacySalesDto> Handle(GetPharmacySalesQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 100);

        // The same definition as PaymentRules.EnsureMayHandleAsync: the pharmacist can collect on everything listed here.
        var q = _db.Invoices.AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled && i.Items.Any() && i.Items.All(x => x.ProductId != null));

        if (_facility.ActiveFacilityId is int fid)
            q = q.Where(i => i.FacilityId == fid);
        if (r.From is DateOnly from)
        {
            var start = DailyCloseMath.DayUtc(from, _clock.LocalTimeZone).Start;
            q = q.Where(i => i.InvoiceDate >= start);
        }
        if (r.To is DateOnly to)
        {
            var end = DailyCloseMath.DayUtc(to, _clock.LocalTimeZone).End;
            q = q.Where(i => i.InvoiceDate < end);
        }
        if (!string.IsNullOrWhiteSpace(r.Search))
        {
            var s = r.Search.Trim();
            q = q.Where(i => i.InvoiceNumber.Contains(s)
                || _db.Patients.Any(p => p.Id == i.PatientId && (p.FullName.Contains(s) || p.MedicalRecordNumber.Contains(s))));
        }

        // What is owed = the smaller of "left on the invoice" and "left of the patient's share" (PaymentRules.OutstandingAsync).
        var sums = q.Select(i => new
        {
            Invoice = i,
            Left = i.TotalAmount - i.PaidAmount,
            PatientLeft = i.TotalAmount - i.InsurerAmount
                - (_db.Payments.Where(p => p.InvoiceId == i.Id && p.InsuranceClaimId == null).Sum(p => (decimal?)p.Amount) ?? 0m)
        });
        if (r.Unpaid)
            sums = sums.Where(x => x.Invoice.Status != InvoiceStatus.Draft && x.Left > 0 && x.PatientLeft > 0);

        var all = await sums.Select(x => new { x.Invoice.Id, x.Invoice.InvoiceDate, x.Invoice.TotalAmount, x.Left, x.PatientLeft }).ToListAsync(ct);
        var owed = all.ToDictionary(x => x.Id, x => Math.Max(0m, Math.Min(x.Left, x.PatientLeft)));
        var ids = all.OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size).Select(x => x.Id).ToList();

        var rows = await _db.Invoices.AsNoTracking().Where(i => ids.Contains(i.Id))
            .Select(i => new
            {
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.PatientId,
                Patient = _db.Patients.Where(p => p.Id == i.PatientId).Select(p => new { p.FullName, p.MedicalRecordNumber }).FirstOrDefault(),
                Lines = i.Items.OrderBy(x => x.Id).Select(x => new PharmacySaleLineDto(x.Description, x.Quantity)).ToList(),
                i.TotalAmount,
                i.PaidAmount,
                i.Status
            })
            .ToListAsync(ct);

        var items = rows.OrderBy(x => ids.IndexOf(x.Id))
            .Select(x => new PharmacySaleRowDto(x.Id, x.InvoiceNumber, DateTime.SpecifyKind(x.InvoiceDate, DateTimeKind.Utc), x.PatientId,
                x.Patient?.FullName ?? "", x.Patient?.MedicalRecordNumber ?? "", x.Lines, x.TotalAmount, x.PaidAmount, owed[x.Id], x.Status))
            .ToList();

        return new PharmacySalesDto(items, all.Count, all.Sum(x => x.TotalAmount), owed.Values.Sum());
    }
}
