using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Inpatient;

// ============================== DTOs ==============================

public sealed class WardDto
{
    public int Id { get; init; }
    public int FacilityId { get; init; }
    public int? DepartmentId { get; init; }
    public required string Name { get; init; }
    public string? Code { get; init; }
    public string? Floor { get; init; }
    public decimal DailyRate { get; init; }
    public bool IsActive { get; init; }
}

public sealed class BedBoardDto
{
    public int TotalBeds { get; init; }
    public int Occupied { get; init; }
    public int Available { get; init; }
    public int Cleaning { get; init; }
    public int OutOfService { get; init; }
    public int OccupancyPercent { get; init; }
    public IReadOnlyList<BedBoardWardDto> Wards { get; init; } = [];
}

public sealed class BedBoardWardDto
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public string? Code { get; init; }
    public string? Floor { get; init; }
    public decimal DailyRate { get; init; }
    public int Occupied { get; init; }
    public IReadOnlyList<BedBoardBedDto> Beds { get; init; } = [];
}

public sealed class BedBoardBedDto
{
    public int Id { get; init; }
    public required string Code { get; init; }
    public BedStatus Status { get; init; }
    public BedOccupantDto? Occupant { get; init; }
}

public sealed class BedOccupantDto
{
    public int AdmissionId { get; init; }
    public int PatientId { get; init; }
    public required string PatientName { get; init; }
    public string? MedicalRecordNumber { get; init; }
    public DateTime AdmittedAt { get; init; }
    public int DaysAdmitted { get; init; }
    public string? DoctorName { get; init; }
    public string? Diagnosis { get; init; }
    public int? LatestNews2 { get; init; }
    public News2Risk? LatestNews2Risk { get; init; }
    public DateTime? LatestVitalsAt { get; init; }
}

public sealed class AdmissionDto
{
    public int Id { get; init; }
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public int WardId { get; init; }
    public string WardName { get; init; } = string.Empty;
    public int BedId { get; init; }
    public string BedCode { get; init; } = string.Empty;
    public int? AttendingDoctorId { get; init; }
    public string? DoctorName { get; init; }
    public DateTime AdmittedAt { get; init; }
    public string? AdmissionReason { get; init; }
    public string? AdmittingDiagnosis { get; init; }
    public AdmissionStatus Status { get; init; }
    public DateTime? DischargedAt { get; init; }
    public DischargeDisposition? Disposition { get; init; }
    public string? DischargeSummary { get; init; }
    public int? StayInvoiceId { get; init; }
    /// <summary>Nights so far (or total, once discharged); minimum 1.</summary>
    public int LengthOfStayDays => Math.Max(1, ((DischargedAt ?? DateTime.UtcNow).Date - AdmittedAt.Date).Days);
}

// ============================== Shared helpers ==============================

internal static class InpatientHelpers
{
    public static async Task<Bed> LoadBedForUpdateAsync(IHrmsDbContext db, IFacilityAccessService access, int bedId, CancellationToken ct)
    {
        var bed = await db.Beds.Include(b => b.Ward).FirstOrDefaultAsync(b => b.Id == bedId, ct)
            ?? throw new NotFoundException("Bed not found.");
        if (!await access.CanAccessFacilityAsync(bed.Ward.FacilityId, ct))
            throw new ForbiddenAccessException("You do not have access to this ward.");
        if (!bed.IsActive || !bed.Ward.IsActive)
            throw new InvalidOperationException($"Bed {bed.Code} is not in use.");
        return bed;
    }

    /// <summary>Nights between admission and discharge in clinic-local days (minimum 1).</summary>
    public static int Nights(DateTime admittedUtc, DateTime dischargedUtc, TimeZoneInfo tz)
    {
        var a = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(admittedUtc, DateTimeKind.Utc), tz).Date;
        var d = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(dischargedUtc, DateTimeKind.Utc), tz).Date;
        return Math.Max(1, (d - a).Days);
    }

    public static IQueryable<AdmissionDto> Project(IHrmsDbContext db, IQueryable<Admission> q, DateTime nowUtc) =>
        q.Select(a => new AdmissionDto
        {
            Id = a.Id,
            PatientId = a.PatientId,
            PatientName = a.Patient.FullName,
            WardId = a.WardId,
            WardName = db.Wards.Where(w => w.Id == a.WardId).Select(w => w.Name).FirstOrDefault() ?? "",
            BedId = a.BedId,
            BedCode = db.Beds.Where(b => b.Id == a.BedId).Select(b => b.Code).FirstOrDefault() ?? "",
            AttendingDoctorId = a.AttendingDoctorId,
            DoctorName = db.StaffMembers.Where(s => s.Id == a.AttendingDoctorId).Select(s => s.FullName).FirstOrDefault(),
            AdmittedAt = a.AdmittedAt,
            AdmissionReason = a.AdmissionReason,
            AdmittingDiagnosis = a.AdmittingDiagnosis,
            Status = a.Status,
            DischargedAt = a.DischargedAt,
            Disposition = a.Disposition,
            DischargeSummary = a.DischargeSummary,
            StayInvoiceId = a.StayInvoiceId
        });
}

// ============================== Wards & beds ==============================

public sealed record CreateWardCommand(string Name, string? Code, string? Floor, int? DepartmentId, decimal DailyRate) : IRequest<WardDto>;

public sealed class CreateWardCommandValidator : AbstractValidator<CreateWardCommand>
{
    public CreateWardCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Code).MaximumLength(20);
        RuleFor(x => x.Floor).MaximumLength(20);
        RuleFor(x => x.DailyRate).GreaterThanOrEqualTo(0);
    }
}

public sealed class CreateWardCommandHandler : IRequestHandler<CreateWardCommand, WardDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;

    public CreateWardCommandHandler(IHrmsDbContext db, IFacilityContextService facility)
    {
        _db = db;
        _facility = facility;
    }

    public async Task<WardDto> Handle(CreateWardCommand r, CancellationToken ct)
    {
        var facilityId = _facility.ActiveFacilityId
            ?? throw new InvalidOperationException("Select a facility first; wards belong to a facility.");

        var ward = new Ward
        {
            FacilityId = facilityId,
            DepartmentId = r.DepartmentId,
            Name = r.Name.Trim(),
            Code = r.Code?.Trim(),
            Floor = r.Floor?.Trim(),
            DailyRate = r.DailyRate
        };
        _db.Wards.Add(ward);
        await _db.SaveChangesAsync(ct);
        return ToDto(ward);
    }

    internal static WardDto ToDto(Ward w) => new()
    {
        Id = w.Id, FacilityId = w.FacilityId, DepartmentId = w.DepartmentId, Name = w.Name, Code = w.Code,
        Floor = w.Floor, DailyRate = w.DailyRate, IsActive = w.IsActive
    };
}

public sealed record UpdateWardCommand(int Id, string Name, string? Code, string? Floor, int? DepartmentId, decimal DailyRate, bool IsActive) : IRequest<WardDto>;

public sealed class UpdateWardCommandValidator : AbstractValidator<UpdateWardCommand>
{
    public UpdateWardCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.DailyRate).GreaterThanOrEqualTo(0);
    }
}

public sealed class UpdateWardCommandHandler : IRequestHandler<UpdateWardCommand, WardDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityAccessService _access;

    public UpdateWardCommandHandler(IHrmsDbContext db, IFacilityAccessService access)
    {
        _db = db;
        _access = access;
    }

    public async Task<WardDto> Handle(UpdateWardCommand r, CancellationToken ct)
    {
        var ward = await _db.Wards.FirstOrDefaultAsync(w => w.Id == r.Id, ct) ?? throw new NotFoundException("Ward not found.");
        if (!await _access.CanAccessFacilityAsync(ward.FacilityId, ct))
            throw new ForbiddenAccessException("You do not have access to this ward.");

        if (!r.IsActive && ward.IsActive &&
            await _db.Beds.AnyAsync(b => b.WardId == ward.Id && b.Status == BedStatus.Occupied, ct))
            throw new InvalidOperationException("The ward still has admitted patients.");

        ward.Name = r.Name.Trim();
        ward.Code = r.Code?.Trim();
        ward.Floor = r.Floor?.Trim();
        ward.DepartmentId = r.DepartmentId;
        ward.DailyRate = r.DailyRate;
        ward.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return CreateWardCommandHandler.ToDto(ward);
    }
}

/// <summary>Adds beds named Prefix + number (e.g. "101-" + 1..4), skipping codes that already exist in the ward.</summary>
public sealed record AddBedsCommand(int WardId, string Prefix, int StartNumber, int Count) : IRequest<int>;

public sealed class AddBedsCommandValidator : AbstractValidator<AddBedsCommand>
{
    public AddBedsCommandValidator()
    {
        RuleFor(x => x.Prefix).MaximumLength(15);
        RuleFor(x => x.StartNumber).InclusiveBetween(0, 9999);
        RuleFor(x => x.Count).InclusiveBetween(1, 100);
    }
}

public sealed class AddBedsCommandHandler : IRequestHandler<AddBedsCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityAccessService _access;

    public AddBedsCommandHandler(IHrmsDbContext db, IFacilityAccessService access)
    {
        _db = db;
        _access = access;
    }

    public async Task<int> Handle(AddBedsCommand r, CancellationToken ct)
    {
        var ward = await _db.Wards.FirstOrDefaultAsync(w => w.Id == r.WardId, ct) ?? throw new NotFoundException("Ward not found.");
        if (!await _access.CanAccessFacilityAsync(ward.FacilityId, ct))
            throw new ForbiddenAccessException("You do not have access to this ward.");

        var existing = (await _db.Beds.Where(b => b.WardId == ward.Id).Select(b => b.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = 0;
        for (var n = r.StartNumber; n < r.StartNumber + r.Count; n++)
        {
            var code = $"{r.Prefix.Trim()}{n}";
            if (existing.Contains(code))
                continue;
            _db.Beds.Add(new Bed { WardId = ward.Id, Code = code, Status = BedStatus.Available });
            added++;
        }
        await _db.SaveChangesAsync(ct);
        return added;
    }
}

public sealed record SetBedStatusCommand(int BedId, BedStatus Status) : IRequest<BedStatus>;

public sealed class SetBedStatusCommandHandler : IRequestHandler<SetBedStatusCommand, BedStatus>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityAccessService _access;

    public SetBedStatusCommandHandler(IHrmsDbContext db, IFacilityAccessService access)
    {
        _db = db;
        _access = access;
    }

    public async Task<BedStatus> Handle(SetBedStatusCommand r, CancellationToken ct)
    {
        if (r.Status == BedStatus.Occupied)
            throw new InvalidOperationException("Beds become occupied only by admitting a patient.");

        var bed = await _db.Beds.Include(b => b.Ward).FirstOrDefaultAsync(b => b.Id == r.BedId, ct)
            ?? throw new NotFoundException("Bed not found.");
        if (!await _access.CanAccessFacilityAsync(bed.Ward.FacilityId, ct))
            throw new ForbiddenAccessException("You do not have access to this ward.");
        if (bed.Status == BedStatus.Occupied)
            throw new InvalidOperationException("Discharge or transfer the patient before changing this bed.");

        bed.Status = r.Status;
        await _db.SaveChangesAsync(ct);
        return bed.Status;
    }
}

// ============================== Admit / transfer / discharge ==============================

public sealed record AdmitPatientCommand(int PatientId, int BedId, int? AttendingDoctorId, string? Reason, string? Diagnosis, string? DiagnosisCode = null) : IRequest<AdmissionDto>;

public sealed class AdmitPatientCommandValidator : AbstractValidator<AdmitPatientCommand>
{
    public AdmitPatientCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.BedId).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(1000);
        RuleFor(x => x.Diagnosis).MaximumLength(1000);
    }
}

public sealed class AdmitPatientCommandHandler : IRequestHandler<AdmitPatientCommand, AdmissionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityAccessService _access;
    private readonly IDateTime _clock;

    public AdmitPatientCommandHandler(IHrmsDbContext db, IFacilityAccessService access, IDateTime clock)
    {
        _db = db;
        _access = access;
        _clock = clock;
    }

    public async Task<AdmissionDto> Handle(AdmitPatientCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct))
            throw new NotFoundException("Patient not found.");

        if (await _db.Admissions.AnyAsync(a => a.PatientId == r.PatientId && a.Status == AdmissionStatus.Admitted, ct))
            throw new InvalidOperationException("The patient is already admitted. Transfer them instead.");

        var bed = await InpatientHelpers.LoadBedForUpdateAsync(_db, _access, r.BedId, ct);
        if (bed.Status != BedStatus.Available)
            throw new InvalidOperationException($"Bed {bed.Code} is {bed.Status}.");
        var diagnosisCode = await Clinical.Icd10.ValidateAsync(_db, r.DiagnosisCode, ct);

        var now = _clock.UtcNow;
        var admission = new Admission
        {
            PatientId = r.PatientId,
            FacilityId = bed.Ward.FacilityId,
            WardId = bed.WardId,
            BedId = bed.Id,
            AttendingDoctorId = r.AttendingDoctorId,
            AdmittedAt = now,
            AdmissionReason = r.Reason?.Trim(),
            AdmittingDiagnosis = r.Diagnosis?.Trim(),
            AdmittingDiagnosisCode = diagnosisCode,
            Status = AdmissionStatus.Admitted
        };
        admission.Movements.Add(new BedMovement { ToBedId = bed.Id, MovedAt = now, Reason = "Admission" });
        bed.Status = BedStatus.Occupied;

        _db.Admissions.Add(admission);
        await _db.SaveChangesAsync(ct);

        return await InpatientHelpers.Project(_db, _db.Admissions.Where(a => a.Id == admission.Id), now).SingleAsync(ct);
    }
}

public sealed record TransferPatientCommand(int AdmissionId, int ToBedId, string? Reason) : IRequest<AdmissionDto>;

public sealed class TransferPatientCommandHandler : IRequestHandler<TransferPatientCommand, AdmissionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityAccessService _access;
    private readonly IDateTime _clock;

    public TransferPatientCommandHandler(IHrmsDbContext db, IFacilityAccessService access, IDateTime clock)
    {
        _db = db;
        _access = access;
        _clock = clock;
    }

    public async Task<AdmissionDto> Handle(TransferPatientCommand r, CancellationToken ct)
    {
        var admission = await _db.Admissions.FirstOrDefaultAsync(a => a.Id == r.AdmissionId, ct)
            ?? throw new NotFoundException("Admission not found.");
        if (admission.Status != AdmissionStatus.Admitted)
            throw new InvalidOperationException("The patient has already been discharged.");
        if (admission.BedId == r.ToBedId)
            throw new InvalidOperationException("The patient is already in this bed.");

        var target = await InpatientHelpers.LoadBedForUpdateAsync(_db, _access, r.ToBedId, ct);
        if (target.Status != BedStatus.Available)
            throw new InvalidOperationException($"Bed {target.Code} is {target.Status}.");

        var current = await _db.Beds.FirstAsync(b => b.Id == admission.BedId, ct);
        current.Status = BedStatus.Cleaning;
        target.Status = BedStatus.Occupied;

        var now = _clock.UtcNow;
        _db.BedMovements.Add(new BedMovement
        {
            AdmissionId = admission.Id, FromBedId = current.Id, ToBedId = target.Id, MovedAt = now, Reason = r.Reason?.Trim()
        });
        admission.BedId = target.Id;
        admission.WardId = target.WardId;
        admission.FacilityId = target.Ward.FacilityId;

        await _db.SaveChangesAsync(ct);
        return await InpatientHelpers.Project(_db, _db.Admissions.Where(a => a.Id == admission.Id), now).SingleAsync(ct);
    }
}

public sealed record DischargePatientCommand(
    int AdmissionId,
    DischargeDisposition Disposition,
    string? Summary,
    bool CreateStayInvoice,
    string? DischargeDiagnosis = null,
    string? DischargeDiagnosisCode = null,
    string? FollowUpInstructions = null) : IRequest<AdmissionDto>;

public sealed class DischargePatientCommandValidator : AbstractValidator<DischargePatientCommand>
{
    public DischargePatientCommandValidator()
    {
        RuleFor(x => x.Disposition).IsInEnum();
        RuleFor(x => x.Summary).MaximumLength(4000);
        RuleFor(x => x.DischargeDiagnosis).MaximumLength(1000);
        RuleFor(x => x.FollowUpInstructions).MaximumLength(2000);
    }
}

public sealed class DischargePatientCommandHandler : IRequestHandler<DischargePatientCommand, AdmissionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public DischargePatientCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdmissionDto> Handle(DischargePatientCommand r, CancellationToken ct)
    {
        var admission = await _db.Admissions.FirstOrDefaultAsync(a => a.Id == r.AdmissionId, ct)
            ?? throw new NotFoundException("Admission not found.");
        if (admission.Status != AdmissionStatus.Admitted)
            throw new InvalidOperationException("The patient has already been discharged.");

        var dischargeCode = await Clinical.Icd10.ValidateAsync(_db, r.DischargeDiagnosisCode, ct);
        var now = _clock.UtcNow;
        var bed = await _db.Beds.Include(b => b.Ward).FirstAsync(b => b.Id == admission.BedId, ct);
        bed.Status = BedStatus.Cleaning;

        admission.DischargeDiagnosis = r.DischargeDiagnosis?.Trim();
        admission.DischargeDiagnosisCode = dischargeCode;
        admission.FollowUpInstructions = r.FollowUpInstructions?.Trim();

        // Inpatient medication orders end with the stay.
        var activeOrders = await _db.MedicationOrders
            .Where(o => o.AdmissionId == admission.Id && o.Status == MedicationOrderStatus.Active)
            .ToListAsync(ct);
        foreach (var order in activeOrders)
        {
            order.Status = MedicationOrderStatus.Completed;
            order.StoppedAt = now;
            order.StopReason = "Discharged";
        }

        admission.Status = AdmissionStatus.Discharged;
        admission.DischargedAt = now;
        admission.Disposition = r.Disposition;
        admission.DischargeSummary = r.Summary?.Trim();

        if (r.CreateStayInvoice && bed.Ward.DailyRate > 0)
        {
            var nights = InpatientHelpers.Nights(admission.AdmittedAt, now, _clock.LocalTimeZone);
            var total = Math.Round(nights * bed.Ward.DailyRate, 2);
            var invoice = new Invoice
            {
                InvoiceNumber = "INV-TMP-" + Guid.NewGuid().ToString("N")[..8],
                FacilityId = admission.FacilityId,
                PatientId = admission.PatientId,
                InvoiceDate = now,
                TotalAmount = total,
                Status = InvoiceStatus.Unpaid
            };
            invoice.Items.Add(new InvoiceItem
            {
                Description = $"Hospital stay – {bed.Ward.Name} ({nights} night{(nights == 1 ? "" : "s")})",
                UnitPrice = bed.Ward.DailyRate,
                Quantity = nights,
                LineTotal = total
            });
            _db.Invoices.Add(invoice);
            await _db.SaveChangesAsync(ct);
            invoice.InvoiceNumber = "INV-" + invoice.Id.ToString("D6");
            admission.StayInvoiceId = invoice.Id;
        }

        await _db.SaveChangesAsync(ct);
        return await InpatientHelpers.Project(_db, _db.Admissions.Where(a => a.Id == admission.Id), now).SingleAsync(ct);
    }
}

// ============================== Queries ==============================

public sealed record GetWardsQuery : IRequest<IReadOnlyList<WardDto>>;

public sealed class GetWardsQueryHandler : IRequestHandler<GetWardsQuery, IReadOnlyList<WardDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;

    public GetWardsQueryHandler(IHrmsDbContext db, IFacilityContextService facility)
    {
        _db = db;
        _facility = facility;
    }

    public async Task<IReadOnlyList<WardDto>> Handle(GetWardsQuery request, CancellationToken ct)
    {
        var q = _db.Wards.AsNoTracking();
        if (_facility.ActiveFacilityId is int f)
            q = q.Where(w => w.FacilityId == f);
        var wards = await q.OrderBy(w => w.Name).ToListAsync(ct);
        return wards.Select(CreateWardCommandHandler.ToDto).ToList();
    }
}

public sealed record GetBedBoardQuery(int? WardId) : IRequest<BedBoardDto>;

/// <summary>Live bed board for the active facility: every bed with its status and current patient.</summary>
public sealed class GetBedBoardQueryHandler : IRequestHandler<GetBedBoardQuery, BedBoardDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetBedBoardQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<BedBoardDto> Handle(GetBedBoardQuery request, CancellationToken ct)
    {
        var wardsQuery = _db.Wards.AsNoTracking().Where(w => w.IsActive);
        if (_facility.ActiveFacilityId is int f)
            wardsQuery = wardsQuery.Where(w => w.FacilityId == f);
        if (request.WardId is int wid)
            wardsQuery = wardsQuery.Where(w => w.Id == wid);

        var wards = await wardsQuery.OrderBy(w => w.Floor).ThenBy(w => w.Name).ToListAsync(ct);
        var wardIds = wards.Select(w => w.Id).ToList();

        var beds = await _db.Beds.AsNoTracking()
            .Where(b => wardIds.Contains(b.WardId) && b.IsActive)
            .ToListAsync(ct);

        // Admissions are hospital-scoped by the global filter.
        var now = _clock.UtcNow;
        var occupants = await _db.Admissions.AsNoTracking()
            .Where(a => a.Status == AdmissionStatus.Admitted && wardIds.Contains(a.WardId))
            .Select(a => new
            {
                a.Id, a.BedId, a.PatientId, a.AdmittedAt, a.AdmittingDiagnosis,
                a.Patient.FullName, a.Patient.MedicalRecordNumber,
                Doctor = _db.StaffMembers.Where(s => s.Id == a.AttendingDoctorId).Select(s => s.FullName).FirstOrDefault(),
                Latest = _db.VitalSigns
                    .Where(v => v.PatientId == a.PatientId && v.RecordedAt >= a.AdmittedAt)
                    .OrderByDescending(v => v.RecordedAt)
                    .Select(v => new { v.News2Score, v.News2Risk, v.RecordedAt })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
        var byBed = occupants.ToDictionary(o => o.BedId);

        var wardDtos = wards.Select(w =>
        {
            var wardBeds = beds.Where(b => b.WardId == w.Id)
                .OrderBy(b => b.Code.Length).ThenBy(b => b.Code)
                .Select(b =>
                {
                    byBed.TryGetValue(b.Id, out var o);
                    return new BedBoardBedDto
                    {
                        Id = b.Id,
                        Code = b.Code,
                        Status = b.Status,
                        Occupant = o is null ? null : new BedOccupantDto
                        {
                            AdmissionId = o.Id,
                            PatientId = o.PatientId,
                            PatientName = o.FullName,
                            MedicalRecordNumber = o.MedicalRecordNumber,
                            AdmittedAt = o.AdmittedAt,
                            DaysAdmitted = InpatientHelpers.Nights(o.AdmittedAt, now, _clock.LocalTimeZone),
                            DoctorName = o.Doctor,
                            Diagnosis = o.AdmittingDiagnosis,
                            LatestNews2 = o.Latest?.News2Score,
                            LatestNews2Risk = o.Latest?.News2Risk,
                            LatestVitalsAt = o.Latest?.RecordedAt
                        }
                    };
                }).ToList();

            return new BedBoardWardDto
            {
                Id = w.Id, Name = w.Name, Code = w.Code, Floor = w.Floor, DailyRate = w.DailyRate,
                Occupied = wardBeds.Count(b => b.Status == BedStatus.Occupied),
                Beds = wardBeds
            };
        }).ToList();

        var total = beds.Count;
        var occupied = beds.Count(b => b.Status == BedStatus.Occupied);
        var inService = beds.Count(b => b.Status != BedStatus.OutOfService);
        return new BedBoardDto
        {
            TotalBeds = total,
            Occupied = occupied,
            Available = beds.Count(b => b.Status == BedStatus.Available),
            Cleaning = beds.Count(b => b.Status == BedStatus.Cleaning),
            OutOfService = beds.Count(b => b.Status == BedStatus.OutOfService),
            OccupancyPercent = inService == 0 ? 0 : (int)Math.Round(100.0 * occupied / inService),
            Wards = wardDtos
        };
    }
}

public sealed record GetAdmissionsQuery(AdmissionStatus? Status, int? PatientId, int Page = 1, int PageSize = 20) : IRequest<Common.Models.PagedResult<AdmissionDto>>;

public sealed class GetAdmissionsQueryHandler : IRequestHandler<GetAdmissionsQuery, Common.Models.PagedResult<AdmissionDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetAdmissionsQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<Common.Models.PagedResult<AdmissionDto>> Handle(GetAdmissionsQuery r, CancellationToken ct)
    {
        var q = _db.Admissions.AsNoTracking();
        if (_facility.ActiveFacilityId is int f)
            q = q.Where(a => a.FacilityId == f);
        if (r.Status.HasValue)
            q = q.Where(a => a.Status == r.Status.Value);
        if (r.PatientId.HasValue)
            q = q.Where(a => a.PatientId == r.PatientId.Value);

        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var items = await InpatientHelpers.Project(_db, q.OrderByDescending(a => a.AdmittedAt).Skip((page - 1) * size).Take(size), _clock.UtcNow)
            .ToListAsync(ct);
        return new Common.Models.PagedResult<AdmissionDto> { Items = items, TotalCount = total };
    }
}
