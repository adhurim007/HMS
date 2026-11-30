using System.Globalization;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Clinical;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Inpatient;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Inpatient;

// ============================== Schedule helper ==============================

/// <summary>Expands a medication order's daily schedule ("08:00,20:00") into concrete dose times.</summary>
public static class MarSchedule
{
    /// <summary>Minutes either side of a scheduled time in which a dose counts as "due".</summary>
    public const int DueWindowMinutes = 60;

    public static IReadOnlyList<TimeSpan> ParseTimes(string? schedule)
    {
        if (string.IsNullOrWhiteSpace(schedule))
            return [];
        var result = new List<TimeSpan>();
        foreach (var part in schedule.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TimeSpan.TryParseExact(part, @"hh\:mm", CultureInfo.InvariantCulture, out var t))
                throw new InvalidOperationException($"Invalid schedule time '{part}'. Use HH:mm, e.g. 08:00,20:00.");
            result.Add(t);
        }
        return result.Distinct().OrderBy(t => t).ToList();
    }

    /// <summary>UTC dose times of an order on one clinic-local day (only inside the order's active window).</summary>
    public static IEnumerable<DateTime> SlotsOn(MedicationOrder order, DateTime localDate, TimeZoneInfo tz)
    {
        if (order.IsPrn)
            yield break;
        foreach (var t in ParseTimes(order.ScheduleTimes))
        {
            var local = DateTime.SpecifyKind(localDate.Date + t, DateTimeKind.Unspecified);
            var utc = TimeZoneInfo.ConvertTimeToUtc(local, tz);
            // A dose scheduled before the order existed is not part of it (15 min tolerance for orders written just after the round).
            if (utc < order.StartAt.AddMinutes(-15))
                continue;
            if (order.EndAt is DateTime end && utc > end)
                continue;
            if (order.StoppedAt is DateTime stopped && utc > stopped)
                continue;
            yield return utc;
        }
    }

    public static string SlotState(DateTime slotUtc, DateTime nowUtc, MedicationAdministration? record)
    {
        if (record is not null)
            return record.Status.ToString();             // Given / Refused / Held / Missed
        if (slotUtc < nowUtc.AddMinutes(-DueWindowMinutes))
            return "Overdue";
        if (slotUtc <= nowUtc.AddMinutes(DueWindowMinutes))
            return "Due";
        return "Upcoming";
    }
}

// ============================== DTOs ==============================

public sealed class MedicationOrderDto
{
    public int Id { get; init; }
    public int AdmissionId { get; init; }
    public int? ProductId { get; init; }
    public required string DrugName { get; init; }
    public required string Dose { get; init; }
    public MedicationRoute Route { get; init; }
    public string? ScheduleTimes { get; init; }
    public bool IsPrn { get; init; }
    public string? Instructions { get; init; }
    public DateTime StartAt { get; init; }
    public DateTime? EndAt { get; init; }
    public MedicationOrderStatus Status { get; init; }
    public string? OrderedByName { get; init; }
    public DateTime? StoppedAt { get; init; }
    public string? StopReason { get; init; }
}

public sealed class MarSlotDto
{
    public DateTime ScheduledFor { get; init; }
    public required string LocalTime { get; init; }
    /// <summary>Given | Refused | Held | Missed | Due | Overdue | Upcoming</summary>
    public required string State { get; init; }
    public string? RecordedByName { get; init; }
    public DateTime? RecordedAt { get; init; }
    public string? Notes { get; init; }
}

public sealed class MarOrderDto
{
    public required MedicationOrderDto Order { get; init; }
    public IReadOnlyList<MarSlotDto> Slots { get; init; } = [];
    /// <summary>PRN doses given on the day.</summary>
    public IReadOnlyList<MarSlotDto> PrnDoses { get; init; } = [];
}

public sealed class MarDto
{
    public int AdmissionId { get; init; }
    public DateTime Date { get; init; }
    public IReadOnlyList<MarOrderDto> Orders { get; init; } = [];
    public int DueCount { get; init; }
    public int OverdueCount { get; init; }
}

public sealed class NursingNoteDto
{
    public int Id { get; init; }
    public DateTime WrittenAt { get; init; }
    public string? AuthorName { get; init; }
    public NursingNoteCategory Category { get; init; }
    public required string Text { get; init; }
}

public sealed class AdmissionDetailDto
{
    public required AdmissionDto Admission { get; init; }
    public string? MedicalRecordNumber { get; init; }
    public DateTime? DateOfBirth { get; init; }
    public string? Allergies { get; init; }
    public string? ChronicConditions { get; init; }
    public string? AdmittingDiagnosisCode { get; init; }
    public string? DischargeDiagnosis { get; init; }
    public string? DischargeDiagnosisCode { get; init; }
    public string? FollowUpInstructions { get; init; }
    public IReadOnlyList<BedMovementDto> Movements { get; init; } = [];
    public Clinical.VitalSignsDto? LatestVitals { get; init; }
}

public sealed record BedMovementDto(DateTime MovedAt, string? FromBed, string ToBed, string? Reason);

// ============================== Shared ==============================

internal static class CareHelpers
{
    public static async Task<Admission> ActiveAdmissionAsync(IHrmsDbContext db, int admissionId, CancellationToken ct)
    {
        var admission = await db.Admissions.FirstOrDefaultAsync(a => a.Id == admissionId, ct)
            ?? throw new NotFoundException("Admission not found.");
        if (admission.Status != AdmissionStatus.Admitted)
            throw new InvalidOperationException("The patient has been discharged; the record is closed.");
        return admission;
    }

    public static MedicationOrderDto ToDto(MedicationOrder o) => new()
    {
        Id = o.Id, AdmissionId = o.AdmissionId, ProductId = o.ProductId, DrugName = o.DrugName, Dose = o.Dose,
        Route = o.Route, ScheduleTimes = o.ScheduleTimes, IsPrn = o.IsPrn, Instructions = o.Instructions,
        StartAt = o.StartAt, EndAt = o.EndAt, Status = o.Status, OrderedByName = o.OrderedByName,
        StoppedAt = o.StoppedAt, StopReason = o.StopReason
    };
}

// ============================== Medication orders ==============================

public sealed record CreateMedicationOrderCommand(
    int AdmissionId,
    int? ProductId,
    string DrugName,
    string Dose,
    MedicationRoute Route,
    string? ScheduleTimes,
    bool IsPrn,
    string? Instructions,
    DateTime? StartAt,
    DateTime? EndAt) : IRequest<MedicationOrderDto>;

public sealed class CreateMedicationOrderCommandValidator : AbstractValidator<CreateMedicationOrderCommand>
{
    public CreateMedicationOrderCommandValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0);
        RuleFor(x => x.DrugName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Dose).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Route).IsInEnum();
        RuleFor(x => x.Instructions).MaximumLength(500);
        RuleFor(x => x.ScheduleTimes).NotEmpty().When(x => !x.IsPrn)
            .WithMessage("Enter the administration times (e.g. 08:00,20:00) or mark the order as PRN.");
        RuleFor(x => x.ScheduleTimes).Matches(@"^\s*([01]\d|2[0-3]):[0-5]\d(\s*,\s*([01]\d|2[0-3]):[0-5]\d)*\s*$")
            .When(x => !string.IsNullOrWhiteSpace(x.ScheduleTimes))
            .WithMessage("Times must be HH:mm separated by commas, e.g. 08:00,14:00,20:00.");
        RuleFor(x => x).Must(x => x.EndAt is null || x.StartAt is null || x.EndAt > x.StartAt)
            .WithMessage("The end must be after the start.");
    }
}

public sealed class CreateMedicationOrderCommandHandler : IRequestHandler<CreateMedicationOrderCommand, MedicationOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public CreateMedicationOrderCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<MedicationOrderDto> Handle(CreateMedicationOrderCommand r, CancellationToken ct)
    {
        var admission = await CareHelpers.ActiveAdmissionAsync(_db, r.AdmissionId, ct);

        string drugName = r.DrugName.Trim();
        if (r.ProductId is int productId)
        {
            drugName = await _db.Products.Where(p => p.Id == productId).Select(p => p.Name).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Product not found.");
        }

        var schedule = r.IsPrn ? null : string.Join(",", MarSchedule.ParseTimes(r.ScheduleTimes).Select(t => t.ToString(@"hh\:mm")));
        var doctorId = await _db.StaffMembers.Where(s => s.UserId == _user.UserId).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct);

        var order = new MedicationOrder
        {
            AdmissionId = admission.Id,
            ProductId = r.ProductId,
            DrugName = drugName,
            Dose = r.Dose.Trim(),
            Route = r.Route,
            ScheduleTimes = schedule,
            IsPrn = r.IsPrn,
            Instructions = r.Instructions?.Trim(),
            StartAt = r.StartAt ?? _clock.UtcNow,
            EndAt = r.EndAt,
            OrderedByDoctorId = doctorId,
            OrderedByName = _user.UserName,
            Status = MedicationOrderStatus.Active
        };
        _db.MedicationOrders.Add(order);
        await _db.SaveChangesAsync(ct);
        return CareHelpers.ToDto(order);
    }
}

public sealed record StopMedicationOrderCommand(int OrderId, string? Reason) : IRequest<MedicationOrderDto>;

public sealed class StopMedicationOrderCommandHandler : IRequestHandler<StopMedicationOrderCommand, MedicationOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public StopMedicationOrderCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<MedicationOrderDto> Handle(StopMedicationOrderCommand r, CancellationToken ct)
    {
        var order = await _db.MedicationOrders.FirstOrDefaultAsync(o => o.Id == r.OrderId, ct)
            ?? throw new NotFoundException("Medication order not found.");
        if (order.Status != MedicationOrderStatus.Active)
            throw new InvalidOperationException("The order is no longer active.");

        order.Status = MedicationOrderStatus.Stopped;
        order.StoppedAt = _clock.UtcNow;
        order.StoppedByName = _user.UserName;
        order.StopReason = r.Reason?.Trim();
        await _db.SaveChangesAsync(ct);
        return CareHelpers.ToDto(order);
    }
}

// ============================== Administration (MAR) ==============================

public sealed record RecordAdministrationCommand(int OrderId, DateTime? ScheduledFor, AdministrationStatus Status, string? Notes)
    : IRequest<MarSlotDto>;

public sealed class RecordAdministrationCommandValidator : AbstractValidator<RecordAdministrationCommand>
{
    public RecordAdministrationCommandValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Notes).NotEmpty().When(x => x.Status is AdministrationStatus.Refused or AdministrationStatus.Held)
            .WithMessage("Give a reason when a dose is refused or held.");
    }
}

public sealed class RecordAdministrationCommandHandler : IRequestHandler<RecordAdministrationCommand, MarSlotDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public RecordAdministrationCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<MarSlotDto> Handle(RecordAdministrationCommand r, CancellationToken ct)
    {
        var order = await _db.MedicationOrders.FirstOrDefaultAsync(o => o.Id == r.OrderId, ct)
            ?? throw new NotFoundException("Medication order not found.");
        await CareHelpers.ActiveAdmissionAsync(_db, order.AdmissionId, ct);
        var now = _clock.UtcNow;

        DateTime? slot = null;
        if (order.IsPrn)
        {
            if (r.ScheduledFor is not null)
                throw new InvalidOperationException("PRN doses are recorded without a scheduled time.");
            if (order.Status != MedicationOrderStatus.Active)
                throw new InvalidOperationException("The order is no longer active.");
        }
        else
        {
            slot = r.ScheduledFor ?? throw new InvalidOperationException("Choose the scheduled dose being recorded.");
            slot = DateTime.SpecifyKind(slot.Value, DateTimeKind.Utc);
            var localDate = TimeZoneInfo.ConvertTimeFromUtc(slot.Value, _clock.LocalTimeZone).Date;
            if (!MarSchedule.SlotsOn(order, localDate, _clock.LocalTimeZone).Any(s => Math.Abs((s - slot.Value).TotalMinutes) < 1))
                throw new InvalidOperationException("That time is not a scheduled dose of this order.");
            if (slot.Value > now.AddMinutes(MarSchedule.DueWindowMinutes))
                throw new InvalidOperationException("This dose is not due yet.");
            if (await _db.MedicationAdministrations.AnyAsync(a => a.MedicationOrderId == order.Id && a.ScheduledFor == slot, ct))
                throw new InvalidOperationException("This dose has already been recorded.");
        }

        var entry = new MedicationAdministration
        {
            MedicationOrderId = order.Id,
            ScheduledFor = slot,
            RecordedAt = now,
            Status = r.Status,
            RecordedByName = _user.UserName,
            Notes = r.Notes?.Trim()
        };
        _db.MedicationAdministrations.Add(entry);
        await _db.SaveChangesAsync(ct);

        return new MarSlotDto
        {
            ScheduledFor = slot ?? now,
            LocalTime = TimeZoneInfo.ConvertTimeFromUtc(slot ?? now, _clock.LocalTimeZone).ToString("HH:mm"),
            State = entry.Status.ToString(),
            RecordedByName = entry.RecordedByName,
            RecordedAt = entry.RecordedAt,
            Notes = entry.Notes
        };
    }
}

public sealed record GetMarQuery(int AdmissionId, DateTime? LocalDate) : IRequest<MarDto>;

/// <summary>Medication administration record for one day: every order with its dose slots and their state.</summary>
public sealed class GetMarQueryHandler : IRequestHandler<GetMarQuery, MarDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetMarQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<MarDto> Handle(GetMarQuery r, CancellationToken ct)
    {
        if (!await _db.Admissions.AnyAsync(a => a.Id == r.AdmissionId, ct))
            throw new NotFoundException("Admission not found.");

        var tz = _clock.LocalTimeZone;
        var now = _clock.UtcNow;
        var day = (r.LocalDate ?? TimeZoneInfo.ConvertTimeFromUtc(now, tz)).Date;
        var dayStartUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day, DateTimeKind.Unspecified), tz);
        var dayEndUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.AddDays(1), DateTimeKind.Unspecified), tz);

        var orders = await _db.MedicationOrders.AsNoTracking()
            .Where(o => o.AdmissionId == r.AdmissionId)
            .Where(o => o.StartAt < dayEndUtc && (o.StoppedAt == null || o.StoppedAt >= dayStartUtc))
            .OrderBy(o => o.IsPrn).ThenBy(o => o.DrugName)
            .ToListAsync(ct);
        var orderIds = orders.Select(o => o.Id).ToList();
        var records = await _db.MedicationAdministrations.AsNoTracking()
            .Where(a => orderIds.Contains(a.MedicationOrderId) &&
                        ((a.ScheduledFor >= dayStartUtc && a.ScheduledFor < dayEndUtc) ||
                         (a.ScheduledFor == null && a.RecordedAt >= dayStartUtc && a.RecordedAt < dayEndUtc)))
            .ToListAsync(ct);

        string Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz).ToString("HH:mm");

        var result = orders.Select(o =>
        {
            var slots = MarSchedule.SlotsOn(o, day, tz).Select(s =>
            {
                var rec = records.FirstOrDefault(x => x.MedicationOrderId == o.Id && x.ScheduledFor is DateTime sf && Math.Abs((sf - s).TotalMinutes) < 1);
                return new MarSlotDto
                {
                    ScheduledFor = s,
                    LocalTime = Local(s),
                    State = MarSchedule.SlotState(s, now, rec),
                    RecordedByName = rec?.RecordedByName,
                    RecordedAt = rec?.RecordedAt,
                    Notes = rec?.Notes
                };
            }).ToList();
            var prn = records.Where(x => x.MedicationOrderId == o.Id && x.ScheduledFor == null)
                .OrderBy(x => x.RecordedAt)
                .Select(x => new MarSlotDto
                {
                    ScheduledFor = x.RecordedAt, LocalTime = Local(x.RecordedAt), State = x.Status.ToString(),
                    RecordedByName = x.RecordedByName, RecordedAt = x.RecordedAt, Notes = x.Notes
                }).ToList();
            return new MarOrderDto { Order = CareHelpers.ToDto(o), Slots = slots, PrnDoses = prn };
        }).ToList();

        return new MarDto
        {
            AdmissionId = r.AdmissionId,
            Date = day,
            Orders = result,
            DueCount = result.Sum(o => o.Slots.Count(s => s.State == "Due")),
            OverdueCount = result.Sum(o => o.Slots.Count(s => s.State == "Overdue"))
        };
    }
}

// ============================== Nursing notes ==============================

public sealed record AddNursingNoteCommand(int AdmissionId, NursingNoteCategory Category, string Text) : IRequest<NursingNoteDto>;

public sealed class AddNursingNoteCommandValidator : AbstractValidator<AddNursingNoteCommand>
{
    public AddNursingNoteCommandValidator()
    {
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(4000);
    }
}

public sealed class AddNursingNoteCommandHandler : IRequestHandler<AddNursingNoteCommand, NursingNoteDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public AddNursingNoteCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<NursingNoteDto> Handle(AddNursingNoteCommand r, CancellationToken ct)
    {
        var admission = await CareHelpers.ActiveAdmissionAsync(_db, r.AdmissionId, ct);
        var note = new NursingNote
        {
            AdmissionId = admission.Id,
            WrittenAt = _clock.UtcNow,
            AuthorName = _user.UserName,
            Category = r.Category,
            Text = r.Text.Trim()
        };
        _db.NursingNotes.Add(note);
        await _db.SaveChangesAsync(ct);
        return new NursingNoteDto { Id = note.Id, WrittenAt = note.WrittenAt, AuthorName = note.AuthorName, Category = note.Category, Text = note.Text };
    }
}

public sealed record GetNursingNotesQuery(int AdmissionId) : IRequest<IReadOnlyList<NursingNoteDto>>;

public sealed class GetNursingNotesQueryHandler : IRequestHandler<GetNursingNotesQuery, IReadOnlyList<NursingNoteDto>>
{
    private readonly IHrmsDbContext _db;

    public GetNursingNotesQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<NursingNoteDto>> Handle(GetNursingNotesQuery r, CancellationToken ct) =>
        await _db.NursingNotes.AsNoTracking()
            .Where(n => n.AdmissionId == r.AdmissionId)
            .OrderByDescending(n => n.WrittenAt)
            .Select(n => new NursingNoteDto { Id = n.Id, WrittenAt = n.WrittenAt, AuthorName = n.AuthorName, Category = n.Category, Text = n.Text })
            .ToListAsync(ct);
}

// ============================== Admission detail ==============================

public sealed record GetAdmissionDetailQuery(int AdmissionId) : IRequest<AdmissionDetailDto>;

public sealed class GetAdmissionDetailQueryHandler : IRequestHandler<GetAdmissionDetailQuery, AdmissionDetailDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetAdmissionDetailQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdmissionDetailDto> Handle(GetAdmissionDetailQuery r, CancellationToken ct)
    {
        var dto = await InpatientHelpers.Project(_db, _db.Admissions.AsNoTracking().Where(a => a.Id == r.AdmissionId), _clock.UtcNow)
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Admission not found.");

        var extra = await _db.Admissions.AsNoTracking().Where(a => a.Id == r.AdmissionId)
            .Select(a => new
            {
                a.AdmittingDiagnosisCode, a.DischargeDiagnosis, a.DischargeDiagnosisCode, a.FollowUpInstructions,
                a.Patient.MedicalRecordNumber, a.Patient.DateOfBirth, a.Patient.Allergies, a.Patient.ChronicConditions
            })
            .FirstAsync(ct);

        var bedCodes = _db.Beds.AsNoTracking();
        var movements = await _db.BedMovements.AsNoTracking()
            .Where(m => m.AdmissionId == r.AdmissionId)
            .OrderBy(m => m.MovedAt)
            .Select(m => new BedMovementDto(
                m.MovedAt,
                bedCodes.Where(b => b.Id == m.FromBedId).Select(b => b.Ward.Name + " " + b.Code).FirstOrDefault(),
                bedCodes.Where(b => b.Id == m.ToBedId).Select(b => b.Ward.Name + " " + b.Code).FirstOrDefault() ?? "",
                m.Reason))
            .ToListAsync(ct);

        var latest = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.PatientId == dto.PatientId && v.RecordedAt >= dto.AdmittedAt)
            .OrderByDescending(v => v.RecordedAt)
            .FirstOrDefaultAsync(ct);

        return new AdmissionDetailDto
        {
            Admission = dto,
            MedicalRecordNumber = extra.MedicalRecordNumber,
            DateOfBirth = extra.DateOfBirth,
            Allergies = extra.Allergies,
            ChronicConditions = extra.ChronicConditions,
            AdmittingDiagnosisCode = extra.AdmittingDiagnosisCode,
            DischargeDiagnosis = extra.DischargeDiagnosis,
            DischargeDiagnosisCode = extra.DischargeDiagnosisCode,
            FollowUpInstructions = extra.FollowUpInstructions,
            Movements = movements,
            LatestVitals = latest is null ? null : Clinical.VitalSignsDto.From(latest)
        };
    }
}
