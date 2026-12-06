using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Diagnostics;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Diagnostics.Laboratory;

public static class SampleBarcodes
{
    /// <summary>Default specimen for tests that do not name one.</summary>
    public const string DefaultSampleType = "Gjak";

    /// <summary>Unique temporary value, replaced by the real barcode once the sample has its id.</summary>
    public static string Placeholder() => "TMP-" + Guid.NewGuid().ToString("N");

    /// <summary>"S" + 8-digit sample id: short, unique and scannable as Code 128.</summary>
    public static string For(int sampleId) => $"S{sampleId:D8}";

    public static async Task AssignAsync(IHrmsDbContext db, IEnumerable<LaboratorySample> samples, CancellationToken ct)
    {
        foreach (var s in samples.Where(s => s.SampleBarcode.StartsWith("TMP-", StringComparison.Ordinal))) s.SampleBarcode = For(s.Id);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Scanners may add spaces or lower-case letters; "s00000123" and " S00000123 " find the same tube.</summary>
    public static string Normalize(string scanned) => scanned.Trim().ToUpperInvariant();
}

public sealed record ScannedSampleDto(
    LaboratorySampleDto Sample, int OrderId, LaboratoryOrderStatus OrderStatus, LabPriority Priority, int PatientId, string PatientName,
    string MedicalRecordNumber, DateTime? DateOfBirth, IReadOnlyList<string> Tests, bool AlreadyReceived);

internal static class SampleScan
{
    public static async Task<ScannedSampleDto> BuildAsync(IHrmsDbContext db, LaboratorySample sample, bool alreadyReceived, CancellationToken ct)
    {
        var order = await db.LaboratoryOrders.AsNoTracking().Include(o => o.Items).ThenInclude(i => i.DiagnosticTest)
            .FirstOrDefaultAsync(o => o.Id == sample.LaboratoryOrderId, ct)
            ?? throw new NotFoundException(Tr.T("No sample with this barcode."));
        var p = await db.Patients.AsNoTracking().Where(x => x.Id == order.PatientId)
            .Select(x => new { x.FullName, x.MedicalRecordNumber, x.DateOfBirth }).FirstAsync(ct);
        var tests = order.Items.Where(i => SameTube(i.DiagnosticTest?.SampleType, sample.SampleType)).Select(i => i.DiagnosticTest!.Name).OrderBy(n => n).ToList();
        if (tests.Count == 0) tests = order.Items.Select(i => i.DiagnosticTest?.Name ?? "").ToList();
        return new ScannedSampleDto(Lab.ToDto(sample), order.Id, order.Status, order.Priority, order.PatientId, p.FullName, p.MedicalRecordNumber,
            p.DateOfBirth, tests, alreadyReceived);
    }

    public static bool SameTube(string? testSampleType, string sampleType) =>
        string.Equals((testSampleType ?? SampleBarcodes.DefaultSampleType).Trim(), sampleType.Trim(), StringComparison.OrdinalIgnoreCase);

    public static async Task<LaboratorySample> FindAsync(IHrmsDbContext db, string barcode, CancellationToken ct)
    {
        var code = SampleBarcodes.Normalize(barcode);
        var sample = await db.LaboratorySamples.FirstOrDefaultAsync(s => s.SampleBarcode == code, ct)
            ?? throw new NotFoundException(Tr.F("No sample with barcode {0}.", code));
        // Samples have no tenant filter of their own: the order (hospital-filtered) must be visible.
        if (!await db.LaboratoryOrders.AnyAsync(o => o.Id == sample.LaboratoryOrderId, ct))
            throw new NotFoundException(Tr.F("No sample with barcode {0}.", code));
        return sample;
    }
}

// ───────────────────────────── commands / queries ─────────────────────────────

/// <summary>
/// One tube per specimen type the ordered tests need (tests without one go to "Gjak"), skipping types already collected.
/// Barcodes are assigned automatically so the labels can be printed right away.
/// </summary>
public sealed record CollectAllSamplesCommand(int OrderId, int CollectedById) : IRequest<IReadOnlyList<LaboratorySampleDto>>;

public sealed class CollectAllSamplesCommandHandler : IRequestHandler<CollectAllSamplesCommand, IReadOnlyList<LaboratorySampleDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public CollectAllSamplesCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<IReadOnlyList<LaboratorySampleDto>> Handle(CollectAllSamplesCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireAsync(_db, r.OrderId, ct);
        if (Lab.IsClosed(order.Status)) throw new InvalidOperationException(Tr.T("Cannot collect sample for this order status."));
        await Lab.RequireStaffAsync(_db, r.CollectedById, "sample collector", ct);

        var have = order.Samples.Where(s => s.RejectedAt == null).Select(s => s.SampleType.Trim().ToLowerInvariant()).ToHashSet();
        var needed = order.Items.Select(i => (i.DiagnosticTest?.SampleType ?? SampleBarcodes.DefaultSampleType).Trim())
            .Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(t => !have.Contains(t.ToLowerInvariant())).ToList();
        if (needed.Count == 0) throw new InvalidOperationException(Tr.T("All tubes of this order are already collected."));

        var samples = needed.Select(t => new LaboratorySample
        {
            LaboratoryOrderId = order.Id, SampleType = t, CollectedAt = _clock.UtcNow, CollectedById = r.CollectedById,
            SampleBarcode = SampleBarcodes.Placeholder()
        }).ToList();
        _db.LaboratorySamples.AddRange(samples);
        if (order.Status is LaboratoryOrderStatus.Ordered or LaboratoryOrderStatus.Paid or LaboratoryOrderStatus.ReTest)
            order.Status = order.Status == LaboratoryOrderStatus.ReTest ? LaboratoryOrderStatus.ReTest : LaboratoryOrderStatus.SampleCollected;
        await _db.SaveChangesAsync(ct);
        await SampleBarcodes.AssignAsync(_db, samples, ct);
        return samples.Select(Lab.ToDto).ToList();
    }
}

/// <summary>What a scanned barcode is: patient, order, tests in the tube and whether the lab already has it.</summary>
public sealed record ScanSampleQuery(string Barcode) : IRequest<ScannedSampleDto>;

public sealed class ScanSampleQueryHandler : IRequestHandler<ScanSampleQuery, ScannedSampleDto>
{
    private readonly IHrmsDbContext _db;
    public ScanSampleQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<ScannedSampleDto> Handle(ScanSampleQuery r, CancellationToken ct)
    {
        var sample = await SampleScan.FindAsync(_db, r.Barcode, ct);
        return await SampleScan.BuildAsync(_db, sample, sample.ReceivedAt != null, ct);
    }
}

/// <summary>Lab reception: the scanned tube is in the laboratory. Scanning it twice is harmless.</summary>
public sealed record ReceiveSampleCommand(string Barcode) : IRequest<ScannedSampleDto>;

public sealed class ReceiveSampleCommandHandler : IRequestHandler<ReceiveSampleCommand, ScannedSampleDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public ReceiveSampleCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<ScannedSampleDto> Handle(ReceiveSampleCommand r, CancellationToken ct)
    {
        var sample = await SampleScan.FindAsync(_db, r.Barcode, ct);
        if (sample.RejectedAt != null) throw new InvalidOperationException(Tr.F("This tube was rejected: {0}. Collect a new sample.", sample.RejectionReason ?? ""));
        var already = sample.ReceivedAt != null;
        if (!already)
        {
            sample.ReceivedAt = _clock.UtcNow;
            sample.ReceivedByName = _user.UserName;
            await _db.SaveChangesAsync(ct);
        }
        return await SampleScan.BuildAsync(_db, sample, already, ct);
    }
}

/// <summary>The tube cannot be analysed; the order goes to re-test so a new sample is collected.</summary>
public sealed record RejectSampleCommand(string Barcode, string Reason) : IRequest<ScannedSampleDto>;

public sealed class RejectSampleCommandValidator : AbstractValidator<RejectSampleCommand>
{
    public RejectSampleCommandValidator()
    {
        RuleFor(x => x.Barcode).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().WithMessage(Tr.T("Write why the sample is rejected.")).MaximumLength(300);
    }
}

public sealed class RejectSampleCommandHandler : IRequestHandler<RejectSampleCommand, ScannedSampleDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public RejectSampleCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<ScannedSampleDto> Handle(RejectSampleCommand r, CancellationToken ct)
    {
        var sample = await SampleScan.FindAsync(_db, r.Barcode, ct);
        if (sample.RejectedAt == null)
        {
            sample.RejectedAt = _clock.UtcNow;
            sample.RejectionReason = r.Reason.Trim();
            var order = await _db.LaboratoryOrders.FirstAsync(o => o.Id == sample.LaboratoryOrderId, ct);
            if (order.Status is LaboratoryOrderStatus.SampleCollected or LaboratoryOrderStatus.InProcess)
                order.Status = LaboratoryOrderStatus.ReTest;
            await _db.SaveChangesAsync(ct);
        }
        return await SampleScan.BuildAsync(_db, sample, sample.ReceivedAt != null, ct);
    }
}

// ───────────────────────────── labels ─────────────────────────────

public sealed record SampleLabel(string Barcode, string PatientName, string MedicalRecordNumber, DateTime? DateOfBirth, string SampleType,
    string Tests, DateTime CollectedAt, bool Urgent);

public interface ISampleLabelRenderer
{
    /// <summary>One 50 × 30 mm label per page, for thermal label printers.</summary>
    byte[] RenderLabels(IReadOnlyList<SampleLabel> labels);
}

/// <summary>Labels of all (not rejected) tubes of an order, or of one tube.</summary>
public sealed record GetSampleLabelsPdfQuery(int OrderId, int? SampleId) : IRequest<PdfDocumentResult>;

public sealed class GetSampleLabelsPdfQueryHandler : IRequestHandler<GetSampleLabelsPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly ISampleLabelRenderer _renderer;
    private readonly IDateTime _clock;
    public GetSampleLabelsPdfQueryHandler(IHrmsDbContext db, ISampleLabelRenderer renderer, IDateTime clock) { _db = db; _renderer = renderer; _clock = clock; }

    public async Task<PdfDocumentResult> Handle(GetSampleLabelsPdfQuery r, CancellationToken ct)
    {
        var order = await _db.LaboratoryOrders.AsNoTracking().Include(o => o.Samples).Include(o => o.Items).ThenInclude(i => i.DiagnosticTest)
            .FirstOrDefaultAsync(o => o.Id == r.OrderId, ct) ?? throw new NotFoundException(Tr.T("Laboratory order not found."));
        var samples = order.Samples.Where(s => !s.IsDeleted && s.RejectedAt == null && (r.SampleId == null || s.Id == r.SampleId)).OrderBy(s => s.Id).ToList();
        if (samples.Count == 0) throw new InvalidOperationException(Tr.T("No collected samples to label."));
        var p = await _db.Patients.AsNoTracking().Where(x => x.Id == order.PatientId)
            .Select(x => new { x.FullName, x.MedicalRecordNumber, x.DateOfBirth }).FirstAsync(ct);

        var labels = samples.Select(s =>
        {
            var tests = order.Items.Where(i => SampleScan.SameTube(i.DiagnosticTest?.SampleType, s.SampleType))
                .Select(i => i.DiagnosticTest?.Code ?? i.DiagnosticTest?.Name ?? "").Where(x => x.Length > 0).ToList();
            return new SampleLabel(s.SampleBarcode, p.FullName, p.MedicalRecordNumber, p.DateOfBirth, s.SampleType, string.Join(", ", tests),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(s.CollectedAt, DateTimeKind.Utc), _clock.LocalTimeZone),
                order.Priority >= LabPriority.High);
        }).ToList();
        return new PdfDocumentResult($"Labels-{order.Id}.pdf", _renderer.RenderLabels(labels));
    }
}
