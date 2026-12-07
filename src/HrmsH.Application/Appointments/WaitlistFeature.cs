using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Appointments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments;

public sealed class WaitlistEntryDto
{
    public int Id { get; init; }
    public int PatientId { get; init; }
    public string PatientName { get; init; } = "";
    public string MedicalRecordNumber { get; init; } = "";
    public string? PatientPhone { get; init; }
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public DateOnly? PreferredFrom { get; init; }
    public DateOnly? PreferredTo { get; init; }
    public string? Notes { get; init; }
    public bool IsUrgent { get; init; }
    public DateTime CreatedAt { get; init; }

    public static IQueryable<WaitlistEntryDto> Project(IHrmsDbContext db, IQueryable<AppointmentWaitlistEntry> q) => q.Select(w => new WaitlistEntryDto
    {
        Id = w.Id,
        PatientId = w.PatientId,
        PatientName = w.Patient.FullName,
        MedicalRecordNumber = w.Patient.MedicalRecordNumber,
        PatientPhone = w.Patient.Phone,
        DoctorId = w.DoctorId,
        DoctorName = db.StaffMembers.Where(s => s.Id == w.DoctorId).Select(s => s.FullName).FirstOrDefault(),
        PreferredFrom = w.PreferredFrom,
        PreferredTo = w.PreferredTo,
        Notes = w.Notes,
        IsUrgent = w.IsUrgent,
        CreatedAt = w.CreatedAt
    });
}

/// <summary>Patients waiting for a free appointment, urgent first. A date keeps those for whom that day suits.</summary>
public sealed record GetWaitlistQuery(int? DoctorId = null, DateOnly? Date = null) : IRequest<IReadOnlyList<WaitlistEntryDto>>;

public sealed class GetWaitlistQueryHandler : IRequestHandler<GetWaitlistQuery, IReadOnlyList<WaitlistEntryDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public GetWaitlistQueryHandler(IHrmsDbContext db, ICurrentClinician clinician) { _db = db; _clinician = clinician; }

    public async Task<IReadOnlyList<WaitlistEntryDto>> Handle(GetWaitlistQuery r, CancellationToken ct)
    {
        var doctorId = (await _clinician.ScopeAsync(ct))?.StaffMemberId ?? r.DoctorId;
        var q = _db.AppointmentWaitlist.AsNoTracking().Where(w => w.Status == WaitlistStatus.Waiting);
        if (doctorId is int d) q = q.Where(w => w.DoctorId == d || w.DoctorId == null);
        if (r.Date is DateOnly day)
            q = q.Where(w => (w.PreferredFrom == null || w.PreferredFrom <= day) && (w.PreferredTo == null || w.PreferredTo >= day));
        return await WaitlistEntryDto.Project(_db, q.OrderByDescending(w => w.IsUrgent).ThenBy(w => w.CreatedAt).Take(200)).ToListAsync(ct);
    }
}

public sealed record AddToWaitlistCommand(int PatientId, int? DoctorId, DateOnly? PreferredFrom, DateOnly? PreferredTo, string? Notes, bool IsUrgent) : IRequest<WaitlistEntryDto>;

public sealed class AddToWaitlistCommandValidator : AbstractValidator<AddToWaitlistCommand>
{
    public AddToWaitlistCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0).WithMessage("Patient is required.");
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.PreferredTo).Must((c, to) => to == null || c.PreferredFrom == null || to >= c.PreferredFrom)
            .WithMessage("The end date must not be before the start date.");
    }
}

public sealed class AddToWaitlistCommandHandler : IRequestHandler<AddToWaitlistCommand, WaitlistEntryDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public AddToWaitlistCommandHandler(IHrmsDbContext db, ICurrentClinician clinician) { _db = db; _clinician = clinician; }

    public async Task<WaitlistEntryDto> Handle(AddToWaitlistCommand r, CancellationToken ct)
    {
        var doctorId = (await _clinician.ScopeAsync(ct))?.StaffMemberId ?? r.DoctorId;
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        if (doctorId is int d && !await _db.StaffMembers.AnyAsync(s => s.Id == d, ct)) throw new NotFoundException(Tr.T("Doctor not found."));
        if (await _db.AppointmentWaitlist.AnyAsync(w => w.PatientId == r.PatientId && w.DoctorId == doctorId && w.Status == WaitlistStatus.Waiting, ct))
            throw new InvalidOperationException(Tr.T("The patient is already on this waiting list."));

        var entry = new AppointmentWaitlistEntry
        {
            PatientId = r.PatientId, DoctorId = doctorId, PreferredFrom = r.PreferredFrom, PreferredTo = r.PreferredTo,
            Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(), IsUrgent = r.IsUrgent
        };
        _db.AppointmentWaitlist.Add(entry);
        await _db.SaveChangesAsync(ct);
        return await WaitlistEntryDto.Project(_db, _db.AppointmentWaitlist.AsNoTracking().Where(w => w.Id == entry.Id)).SingleAsync(ct);
    }
}

public sealed record RemoveFromWaitlistCommand(int Id) : IRequest;

public sealed class RemoveFromWaitlistCommandValidator : AbstractValidator<RemoveFromWaitlistCommand>
{
    public RemoveFromWaitlistCommandValidator() => RuleFor(x => x.Id).GreaterThan(0);
}

public sealed class RemoveFromWaitlistCommandHandler : IRequestHandler<RemoveFromWaitlistCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public RemoveFromWaitlistCommandHandler(IHrmsDbContext db, ICurrentClinician clinician) { _db = db; _clinician = clinician; }

    public async Task Handle(RemoveFromWaitlistCommand r, CancellationToken ct)
    {
        var entry = await _db.AppointmentWaitlist.FirstOrDefaultAsync(w => w.Id == r.Id, ct)
            ?? throw new NotFoundException(Tr.T("Waiting list entry not found."));
        if (entry.DoctorId is int d) await _clinician.EnsureOwnsAsync(d, "entry", ct);
        if (entry.Status == WaitlistStatus.Waiting) entry.Status = WaitlistStatus.Removed;
        await _db.SaveChangesAsync(ct);
    }
}
