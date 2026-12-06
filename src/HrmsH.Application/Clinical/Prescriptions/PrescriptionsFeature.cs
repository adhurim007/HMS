using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Pharmacy.Sales.Commands;
using HrmsH.Application.Pharmacy.Stock.StockAllocation;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical.Prescriptions;

// ───────────────────────────── DTOs (JSON shape unchanged from the old controller) ─────────────────────────────

public sealed class PrescriptionItemDto
{
    public int Id { get; init; }
    public int ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string? Dosage { get; init; }
    public string? Frequency { get; init; }
    public string? Duration { get; init; }
    public int Quantity { get; init; }
    public string? Instructions { get; init; }
}

public sealed class PrescriptionDto
{
    public int Id { get; init; }
    public int VisitId { get; init; }
    public int PatientId { get; init; }
    public int? DoctorId { get; init; }
    public string? Notes { get; init; }
    public PrescriptionStatus Status { get; init; }
    public string? AllergyOverrideReason { get; init; }
    public IReadOnlyList<PrescriptionItemDto> Items { get; init; } = [];
}

public sealed class PrescriptionListItemDto
{
    public int Id { get; init; }
    public int VisitId { get; init; }
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public DateTime CreatedAt { get; init; }
    public PrescriptionStatus Status { get; init; }
}

public sealed record PrescriptionPage(IReadOnlyList<PrescriptionListItemDto> Items, int TotalCount);

internal static class Rx
{
    public static PrescriptionDto ToDto(Prescription p) => new()
    {
        Id = p.Id,
        VisitId = p.VisitId,
        PatientId = p.PatientId,
        DoctorId = p.DoctorId,
        Notes = p.Notes,
        Status = p.Status,
        AllergyOverrideReason = p.AllergyOverrideReason,
        Items = p.Items.OrderBy(i => i.Id).Select(i => new PrescriptionItemDto
        {
            Id = i.Id,
            ProductId = i.ProductId,
            ProductName = i.ProductName,
            Dosage = i.Dosage,
            Frequency = i.Frequency,
            Duration = i.Duration,
            Quantity = i.Quantity,
            Instructions = i.Instructions
        }).ToList()
    };

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

// ───────────────────────────── queries ─────────────────────────────

public sealed record GetPrescriptionsQuery(
    int Page = 1, int PageSize = 20, int? PatientId = null, int? DoctorId = null, PrescriptionStatus? Status = null,
    DateTime? From = null, DateTime? To = null, string? Search = null) : IRequest<PrescriptionPage>;

public sealed class GetPrescriptionsQueryHandler : IRequestHandler<GetPrescriptionsQuery, PrescriptionPage>
{
    private readonly IHrmsDbContext _db;
    public GetPrescriptionsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<PrescriptionPage> Handle(GetPrescriptionsQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 200);

        var q = _db.Prescriptions.AsNoTracking();
        if (r.PatientId is int pid) q = q.Where(p => p.PatientId == pid);
        if (r.DoctorId is int did) q = q.Where(p => p.DoctorId == did);
        if (r.Status is PrescriptionStatus st) q = q.Where(p => p.Status == st);
        if (r.From is DateTime f) q = q.Where(p => p.CreatedAt >= f);
        if (r.To is DateTime t) q = q.Where(p => p.CreatedAt <= t);
        if (!string.IsNullOrWhiteSpace(r.Search))
        {
            var term = r.Search.Trim();
            q = q.Where(p => p.Patient.FullName.Contains(term) || p.Patient.MedicalRecordNumber.Contains(term) ||
                             (p.Doctor != null && p.Doctor.FullName.Contains(term)));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(p => new PrescriptionListItemDto
            {
                Id = p.Id,
                VisitId = p.VisitId,
                PatientId = p.PatientId,
                PatientName = p.Patient.FullName,
                DoctorId = p.DoctorId,
                DoctorName = p.Doctor != null ? p.Doctor.FullName : null,
                CreatedAt = p.CreatedAt,
                Status = p.Status
            })
            .ToListAsync(ct);
        return new PrescriptionPage(items, total);
    }
}

public sealed record GetPrescriptionByVisitQuery(int VisitId) : IRequest<PrescriptionDto?>;

public sealed class GetPrescriptionByVisitQueryHandler : IRequestHandler<GetPrescriptionByVisitQuery, PrescriptionDto?>
{
    private readonly IHrmsDbContext _db;
    public GetPrescriptionByVisitQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<PrescriptionDto?> Handle(GetPrescriptionByVisitQuery r, CancellationToken ct)
    {
        var p = await _db.Prescriptions.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.VisitId == r.VisitId, ct);
        return p is null ? null : Rx.ToDto(p);
    }
}

// ───────────────────────────── write / update ─────────────────────────────

public sealed record PrescriptionItemInput(int ProductId, string? Dosage, string? Frequency, string? Duration, int Quantity, string? Instructions);

/// <param name="AllergyOverrideReason">Required when a medicine conflicts with the patient's allergies; kept on the prescription.</param>
public sealed record UpsertPrescriptionCommand(int VisitId, string? Notes, IReadOnlyList<PrescriptionItemInput> Items, string? AllergyOverrideReason = null) : IRequest<PrescriptionDto>;

public sealed class UpsertPrescriptionCommandValidator : AbstractValidator<UpsertPrescriptionCommand>
{
    public UpsertPrescriptionCommandValidator()
    {
        RuleFor(x => x.VisitId).GreaterThan(0).WithMessage("VisitId is required.");
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Items).NotNull();
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.ProductId).GreaterThan(0).WithMessage("Select a medicine for every line.");
            i.RuleFor(x => x.Quantity).InclusiveBetween(1, 1000).WithMessage("Quantity must be between 1 and 1000.");
            i.RuleFor(x => x.Dosage).MaximumLength(200);
            i.RuleFor(x => x.Frequency).MaximumLength(200);
            i.RuleFor(x => x.Duration).MaximumLength(200);
            i.RuleFor(x => x.Instructions).MaximumLength(1000);
        });
    }
}

public sealed class UpsertPrescriptionCommandHandler : IRequestHandler<UpsertPrescriptionCommand, PrescriptionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public UpsertPrescriptionCommandHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<PrescriptionDto> Handle(UpsertPrescriptionCommand r, CancellationToken ct)
    {
        var visit = await _db.Visits.FirstOrDefaultAsync(v => v.Id == r.VisitId, ct)
                    ?? throw new NotFoundException("Visit not found.");

        // A doctor may only prescribe on their own visits (admins and managers may correct any).
        if (_user.IsInRole("Doctor") && !_user.IsSuperAdmin && !_user.IsHospitalAdmin && !_user.IsInRole("Manager") && _user.UserId is int uid)
        {
            var staffId = await _db.StaffMembers.AsNoTracking().Where(s => s.UserId == uid).Select(s => s.Id).FirstOrDefaultAsync(ct);
            if (staffId != 0 && visit.DoctorId is int visitDoctorId && visitDoctorId != staffId)
                throw new ForbiddenAccessException("You can only prescribe on your own visits.");
        }

        var productIds = r.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        var unknown = productIds.Where(id => !products.ContainsKey(id)).ToList();
        if (unknown.Count > 0)
            throw new InvalidOperationException($"Unknown medicine id(s): {string.Join(", ", unknown)}.");

        var entity = await _db.Prescriptions.Include(p => p.Items).FirstOrDefaultAsync(p => p.VisitId == r.VisitId, ct);
        if (entity is null)
        {
            entity = new Prescription { VisitId = visit.Id, PatientId = visit.PatientId, DoctorId = visit.DoctorId, Status = PrescriptionStatus.Draft };
            _db.Prescriptions.Add(entity);
        }
        else if (entity.Status is PrescriptionStatus.Dispensed or PrescriptionStatus.Cancelled)
        {
            throw new InvalidOperationException(entity.Status == PrescriptionStatus.Dispensed
                ? "This prescription has already been dispensed and can no longer be changed."
                : "This prescription is cancelled and can no longer be changed.");
        }

        // Safety check: an allergy conflict or a major interaction (within the prescription or with the patient's
        // current therapy) needs a stated reason before the prescription is saved.
        var safety = await HrmsH.Application.Clinical.Allergies.MedicationSafety.CheckAsync(
            _db, DateTime.UtcNow, visit.PatientId, productIds, entity.Id == 0 ? null : entity.Id, ct);
        if (safety.NeedsReason && string.IsNullOrWhiteSpace(r.AllergyOverrideReason))
            throw new HrmsH.Application.Clinical.Allergies.AllergyConflictException(safety.AllergyConflicts, safety.Interactions);
        entity.AllergyOverrideReason = safety.NeedsReason ? r.AllergyOverrideReason!.Trim() : null;

        entity.Notes = Rx.Clean(r.Notes);
        _db.PrescriptionItems.RemoveRange(entity.Items);
        entity.Items.Clear();
        foreach (var i in r.Items)
        {
            var product = products[i.ProductId];
            entity.Items.Add(new PrescriptionItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Dosage = Rx.Clean(i.Dosage),
                Frequency = Rx.Clean(i.Frequency),
                Duration = Rx.Clean(i.Duration),
                Quantity = i.Quantity,
                Instructions = Rx.Clean(i.Instructions)
            });
        }

        await _db.SaveChangesAsync(ct);
        return Rx.ToDto(entity);
    }
}

// ───────────────────────────── dispense ─────────────────────────────

public sealed record DispenseItemInput(int PrescriptionItemId, int Quantity);

/// <param name="SafetyOverrideReason">The pharmacist's reason for dispensing despite an allergy conflict or a major interaction.</param>
public sealed record DispensePrescriptionCommand(int PrescriptionId, IReadOnlyList<DispenseItemInput> Items, string? SafetyOverrideReason = null) : IRequest<int>;

/// <summary>
/// Dispenses a prescription through a pharmacy sale (FEFO stock allocation, sale invoice and stock movements). As a command it runs inside one
/// transaction (TransactionBehavior), so a failure part-way (e.g. not enough stock for the third medicine) leaves the
/// stock, the invoice and the prescription exactly as they were. Returns the invoice id.
/// </summary>
public sealed class DispensePrescriptionCommandHandler : IRequestHandler<DispensePrescriptionCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly IMediator _mediator;
    private readonly IFacilityContextService _facility;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public DispensePrescriptionCommandHandler(IHrmsDbContext db, IMediator mediator, IFacilityContextService facility,
        ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _mediator = mediator;
        _facility = facility;
        _user = user;
        _clock = clock;
    }

    public async Task<int> Handle(DispensePrescriptionCommand r, CancellationToken ct)
    {
        var prescription = await _db.Prescriptions.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == r.PrescriptionId, ct)
                           ?? throw new NotFoundException("Prescription not found.");
        if (prescription.Status == PrescriptionStatus.Cancelled) throw new InvalidOperationException("Cannot dispense a cancelled prescription.");
        if (prescription.Status == PrescriptionStatus.Dispensed) throw new InvalidOperationException("Prescription is already dispensed.");

        // Requested quantity per line; lines not mentioned are dispensed in full, 0 skips a line.
        var requested = new Dictionary<int, int>();
        foreach (var i in r.Items)
        {
            var line = prescription.Items.FirstOrDefault(x => x.Id == i.PrescriptionItemId)
                       ?? throw new InvalidOperationException($"Line {i.PrescriptionItemId} is not part of this prescription.");
            if (i.Quantity < 0) throw new InvalidOperationException("Quantity cannot be negative.");
            if (i.Quantity > line.Quantity)
                throw new InvalidOperationException($"{line.ProductName}: cannot dispense {i.Quantity}, only {line.Quantity} prescribed.");
            requested[line.Id] = i.Quantity;
        }

        var lines = prescription.Items
            .Select(i => (Item: i, Qty: requested.TryGetValue(i.Id, out var q) ? q : i.Quantity))
            .Where(x => x.Qty > 0)
            .ToList();
        if (lines.Count == 0) throw new InvalidOperationException("No items to dispense.");

        var perProduct = lines.GroupBy(x => x.Item.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));

        // The pharmacist checks again at the counter: the patient's therapy may have changed since the prescription was written.
        var safety = await HrmsH.Application.Clinical.Allergies.MedicationSafety.CheckAsync(
            _db, _clock.UtcNow, prescription.PatientId, perProduct.Keys.ToList(), prescription.Id, ct);
        HrmsH.Application.Clinical.Allergies.MedicationSafety.RequireReasonOrRecord(
            _db, _user, safety, r.SafetyOverrideReason, prescription.PatientId, "Prescription", prescription.Id);

        // Check stock for every medicine first, so "not enough X" is reported before anything is written.
        var allocator = new FefoStockAllocator(_db, _facility.ActiveFacilityId);
        foreach (var (productId, qty) in perProduct)
            await allocator.AllocateForSale(productId, qty, ct);

        // Medicines are always billed through a pharmacy sale: FEFO batches, stock movements and COGS in one place.
        var invoice = await _mediator.Send(new CreatePharmacySaleCommand(
            prescription.PatientId, perProduct.Select(kv => new PharmacySaleItemInput(kv.Key, kv.Value)).ToList()) { SafetyChecked = true }, ct);

        foreach (var (item, _) in lines) item.IsBilled = true;
        prescription.Status = PrescriptionStatus.Dispensed;
        await _db.SaveChangesAsync(ct);
        return invoice.Id;
    }
}

// ───────────────────────────── printable prescription ─────────────────────────────

public sealed record PrescriptionPrintLine(string Medicine, string? Dosage, string? Frequency, string? Duration, int Quantity, string? Instructions);

public sealed record PrescriptionPrintModel(
    DocumentHeader Header,
    DocumentPatient Patient,
    int PrescriptionId,
    DateTime IssuedAt,
    string? DoctorName,
    string? Diagnosis,
    string? Notes,
    PrescriptionStatus Status,
    IReadOnlyList<PrescriptionPrintLine> Lines,
    DateTime PrintedAt,
    string? PrintedBy);

public interface IPrescriptionRenderer
{
    byte[] RenderPrescription(PrescriptionPrintModel model);
}

public sealed record GetPrescriptionPdfQuery(int PrescriptionId) : IRequest<PdfDocumentResult>;

public sealed class GetPrescriptionPdfQueryHandler : IRequestHandler<GetPrescriptionPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IPrescriptionRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetPrescriptionPdfQueryHandler(IHrmsDbContext db, IPrescriptionRenderer renderer, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _renderer = renderer;
        _user = user;
        _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetPrescriptionPdfQuery r, CancellationToken ct)
    {
        var p = await _db.Prescriptions.AsNoTracking()
            .Where(x => x.Id == r.PrescriptionId)
            .Select(x => new
            {
                x.Id, x.CreatedAt, x.Notes, x.Status, x.VisitId,
                Doctor = x.Doctor != null ? x.Doctor.FullName : null,
                Patient = new { x.Patient.FullName, x.Patient.MedicalRecordNumber, x.Patient.Phone, x.Patient.DateOfBirth, x.Patient.HospitalId },
                Items = x.Items.OrderBy(i => i.Id)
                    .Select(i => new PrescriptionPrintLine(i.ProductName, i.Dosage, i.Frequency, i.Duration, i.Quantity, i.Instructions))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Prescription not found.");
        if (p.Items.Count == 0) throw new InvalidOperationException("The prescription has no medicines to print.");

        var visit = await _db.Visits.AsNoTracking().Where(v => v.Id == p.VisitId)
            .Select(v => new { v.Diagnosis, v.FacilityId }).FirstOrDefaultAsync(ct);
        string? facilityName = null;
        if (visit?.FacilityId is int fid)
            facilityName = await _db.Facilities.AsNoTracking().Where(f => f.Id == fid).Select(f => f.Name).FirstOrDefaultAsync(ct);
        var header = await DocumentBranding.LoadAsync(_db, p.Patient.HospitalId, facilityName, ct);

        var tz = _clock.LocalTimeZone;
        DateTime Local(DateTime d) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(d, DateTimeKind.Utc), tz);

        var model = new PrescriptionPrintModel(
            header,
            new DocumentPatient(p.Patient.FullName, p.Patient.MedicalRecordNumber, p.Patient.Phone, p.Patient.DateOfBirth),
            p.Id, Local(p.CreatedAt), p.Doctor, visit?.Diagnosis, p.Notes, p.Status, p.Items, Local(_clock.UtcNow), _user.UserName);

        return new PdfDocumentResult($"Rx-{p.Id:D6}.pdf", _renderer.RenderPrescription(model));
    }
}
