using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Diagnostics;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Diagnostics.Documents;

public sealed record LabReportRow(string Test, string Value, string? Unit, string? ReferenceRange, LaboratoryResultFlag Flag);

public sealed record LabReportModel(
    DocumentHeader Header,
    DocumentPatient Patient,
    string? Gender,
    int OrderId,
    DateTime OrderedAt,
    string? ReferringDoctor,
    string? ClinicalIndication,
    DateTime? SampleCollectedAt,
    string? SampleBarcodes,
    IReadOnlyList<LabReportRow> Rows,
    bool IsValidated,
    string? ValidatedBy,
    DateTime? ValidatedAt,
    DateTime PrintedAt,
    string? PrintedBy);

public interface ILabReportRenderer
{
    byte[] RenderLabReport(LabReportModel model);
}

public sealed record GetLabReportPdfQuery(int OrderId) : IRequest<PdfDocumentResult>;

/// <summary>
/// Laboratory results report. Orders that are not validated yet are printed with a "PRELIMINARY" banner.
/// </summary>
public sealed class GetLabReportPdfQueryHandler : IRequestHandler<GetLabReportPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly ILabReportRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetLabReportPdfQueryHandler(IHrmsDbContext db, ILabReportRenderer renderer, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _renderer = renderer;
        _user = user;
        _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetLabReportPdfQuery request, CancellationToken ct)
    {
        var order = await _db.LaboratoryOrders.AsNoTracking()
            .Where(o => o.Id == request.OrderId)
            .Select(o => new
            {
                o.Id, o.PatientId, o.FacilityId, o.OrderedAt, o.ClinicalIndication, o.Status,
                o.ValidatedAt,
                Referring = _db.StaffMembers.Where(s => s.Id == o.ReferringDoctorId).Select(s => s.FullName).FirstOrDefault(),
                Validator = _db.StaffMembers.Where(s => s.Id == o.ValidatedById).Select(s => s.FullName).FirstOrDefault(),
                Rows = o.Items
                    .OrderBy(i => i.Id)
                    .SelectMany(i => i.Results.Select(r => new { Test = i.DiagnosticTest.Name, r.Value, r.Unit, r.ReferenceRange, r.Flag, r.Id }))
                    .ToList(),
                Pending = o.Items.Where(i => !i.Results.Any()).Select(i => i.DiagnosticTest.Name).ToList(),
                Samples = _db.LaboratorySamples.Where(s => s.LaboratoryOrderId == o.Id)
                    .Select(s => new { s.CollectedAt, s.SampleBarcode }).ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Laboratory order not found.");

        var patient = await _db.Patients.AsNoTracking()
            .Where(p => p.Id == order.PatientId)
            .Select(p => new { p.FullName, p.MedicalRecordNumber, p.Phone, p.DateOfBirth, p.Gender, p.HospitalId })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Patient not found.");

        string? facilityName = null;
        var hospitalId = patient.HospitalId;
        if (order.FacilityId is int fid)
        {
            var f = await _db.Facilities.AsNoTracking().Where(x => x.Id == fid)
                .Select(x => new { x.Name, x.HospitalId }).FirstOrDefaultAsync(ct);
            facilityName = f?.Name;
            hospitalId ??= f?.HospitalId;
        }
        var hospital = hospitalId is int hid
            ? await _db.Hospitals.AsNoTracking().Where(h => h.Id == hid).Select(h => new { h.Name, h.Address }).FirstOrDefaultAsync(ct)
            : null;

        var tz = _clock.LocalTimeZone;
        DateTime Local(DateTime d) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(d, DateTimeKind.Utc), tz);

        // Keep the latest result per test (re-tests add newer rows).
        var rows = order.Rows
            .GroupBy(r => r.Test)
            .Select(g => g.OrderByDescending(r => r.Id).First())
            .Select(r => new LabReportRow(r.Test, r.Value, r.Unit, r.ReferenceRange, r.Flag))
            .Concat(order.Pending.Select(t => new LabReportRow(t, "pending", null, null, LaboratoryResultFlag.Normal)))
            .ToList();

        var validated = order.Status is LaboratoryOrderStatus.Validated or LaboratoryOrderStatus.Delivered;

        var model = new LabReportModel(
            new DocumentHeader(hospital?.Name ?? "Hospital", hospital?.Address, facilityName),
            new DocumentPatient(patient.FullName, patient.MedicalRecordNumber, patient.Phone, patient.DateOfBirth),
            patient.Gender.ToString(),
            order.Id,
            Local(order.OrderedAt),
            order.Referring,
            order.ClinicalIndication,
            order.Samples.Count == 0 ? null : Local(order.Samples.Min(s => s.CollectedAt)),
            order.Samples.Count == 0 ? null : string.Join(", ", order.Samples.Select(s => s.SampleBarcode)),
            rows,
            validated,
            order.Validator,
            order.ValidatedAt is DateTime va ? Local(va) : null,
            Local(_clock.UtcNow),
            _user.UserName);

        return new PdfDocumentResult($"Lab-{order.Id:D6}.pdf", _renderer.RenderLabReport(model));
    }
}
