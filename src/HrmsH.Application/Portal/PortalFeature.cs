using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Diagnostics.Documents;
using HrmsH.Application.Staff.Doctors.Queries;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Portal;

/// <summary>
/// Everything a signed-in patient can see or do. The patient is always taken from the token
/// (<see cref="ICurrentUserService.PatientId"/>), never from the request, and every query filters on it.
/// Internal clinical notes are not exposed; laboratory results only once validated.
/// </summary>
internal static class PortalPatient
{
    public static int Require(ICurrentUserService user) =>
        user.PatientId ?? throw new ForbiddenAccessException("This page is for patients signed in to the portal.");

    /// <summary>Appointment times are stored as clinic wall-clock times.</summary>
    public static DateTime LocalNow(IDateTime clock) => TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, clock.LocalTimeZone);
}

public static class PortalRules
{
    /// <summary>How many open (pending/confirmed, future) appointments a patient may hold at once.</summary>
    public const int MaxOpenAppointments = 3;

    /// <summary>A patient can cancel online until this many hours before the appointment.</summary>
    public const int CancelUntilHoursBefore = 24;

    /// <summary>Earliest booking: at least this many hours ahead, so reception can confirm.</summary>
    public const int BookAtLeastHoursAhead = 2;

    /// <summary>How far ahead a patient can look for free slots.</summary>
    public const int MaxDaysAhead = 60;
}

// ───────────────────────────── DTOs ─────────────────────────────

public sealed record PortalAppointmentDto(
    int Id, DateTime Start, DateTime? End, string? Doctor, string? Department, string Status, string? Reason, bool CanCancel);

public sealed record PortalOverviewDto(
    string FullName, string MedicalRecordNumber, string? Email, string? Phone, string? Address, DateTime? DateOfBirth,
    IReadOnlyList<PortalAppointmentDto> UpcomingAppointments, decimal Balance, int UnpaidInvoices, int ResultsLast90Days, int Prescriptions);

public sealed record PortalVisitDto(int Id, DateTime Date, string? Doctor, string? Department, string? Diagnosis, string? DiagnosisCode);

public sealed record PortalResultRowDto(string Test, string Value, string? Unit, string? ReferenceRange, string Flag);

public sealed record PortalLabOrderDto(int Id, DateTime OrderedAt, DateTime? ValidatedAt, string? Doctor, IReadOnlyList<PortalResultRowDto> Results);

public sealed record PortalPrescriptionItemDto(string Medicine, string? Dosage, string? Frequency, string? Duration, int Quantity, string? Instructions);

public sealed record PortalPrescriptionDto(int Id, DateTime Date, string? Doctor, string Status, IReadOnlyList<PortalPrescriptionItemDto> Items);

public sealed record PortalInvoiceDto(int Id, string Number, DateTime Date, decimal Total, decimal InsurerShare, decimal PatientShare, decimal PatientPaid, decimal Balance, string Status);

public sealed record PortalDoctorDto(int Id, string FullName, string? Specialty, string? Department);

public sealed record PortalSlotDto(DateTime Start, DateTime End);

// ───────────────────────────── overview & lists ─────────────────────────────

public sealed record GetPortalOverviewQuery : IRequest<PortalOverviewDto>;

public sealed class GetPortalOverviewQueryHandler : IRequestHandler<GetPortalOverviewQuery, PortalOverviewDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    private readonly IMediator _mediator;

    public GetPortalOverviewQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, IMediator mediator)
    {
        _db = db;
        _user = user;
        _clock = clock;
        _mediator = mediator;
    }

    public async Task<PortalOverviewDto> Handle(GetPortalOverviewQuery request, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var p = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid, ct) ?? throw new NotFoundException("Patient not found.");

        var appointments = await _mediator.Send(new GetPortalAppointmentsQuery(), ct);
        var invoices = await _mediator.Send(new GetPortalInvoicesQuery(), ct);
        var since = _clock.UtcNow.AddDays(-90);
        var results = await _db.LaboratoryOrders.AsNoTracking().CountAsync(o => o.PatientId == pid && o.ValidatedAt >= since &&
            (o.Status == LaboratoryOrderStatus.Validated || o.Status == LaboratoryOrderStatus.Delivered), ct);
        var prescriptions = await _db.Prescriptions.AsNoTracking().CountAsync(x => x.PatientId == pid && x.Status != PrescriptionStatus.Cancelled, ct);

        var now = PortalPatient.LocalNow(_clock);
        return new PortalOverviewDto(p.FullName, p.MedicalRecordNumber, p.Email, p.Phone, p.Address, p.DateOfBirth,
            appointments.Where(a => a.Start >= now && a.Status is "Pending" or "Confirmed").OrderBy(a => a.Start).Take(3).ToList(),
            invoices.Sum(i => i.Balance), invoices.Count(i => i.Balance > 0), results, prescriptions);
    }
}

public sealed record GetPortalAppointmentsQuery : IRequest<IReadOnlyList<PortalAppointmentDto>>;

public sealed class GetPortalAppointmentsQueryHandler : IRequestHandler<GetPortalAppointmentsQuery, IReadOnlyList<PortalAppointmentDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetPortalAppointmentsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<IReadOnlyList<PortalAppointmentDto>> Handle(GetPortalAppointmentsQuery request, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var cancelLimit = PortalPatient.LocalNow(_clock).AddHours(PortalRules.CancelUntilHoursBefore);
        var rows = await _db.Appointments.AsNoTracking()
            .Where(a => a.PatientId == pid)
            .OrderByDescending(a => a.ScheduledStart)
            .Take(200)
            .Select(a => new
            {
                a.Id, a.ScheduledStart, a.ScheduledEnd, a.Status, a.Reason,
                Doctor = _db.StaffMembers.Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefault(),
                Department = _db.Departments.Where(d => d.Id == a.DepartmentId).Select(d => d.Name).FirstOrDefault()
            })
            .ToListAsync(ct);
        return rows.Select(a => new PortalAppointmentDto(a.Id, a.ScheduledStart, a.ScheduledEnd, a.Doctor, a.Department, a.Status.ToString(), a.Reason,
            a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed && a.ScheduledStart > cancelLimit)).ToList();
    }
}

public sealed record GetPortalVisitsQuery : IRequest<IReadOnlyList<PortalVisitDto>>;

public sealed class GetPortalVisitsQueryHandler : IRequestHandler<GetPortalVisitsQuery, IReadOnlyList<PortalVisitDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetPortalVisitsQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<IReadOnlyList<PortalVisitDto>> Handle(GetPortalVisitsQuery request, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        // Diagnosis only: chief complaint, notes and clinical forms are working notes for staff.
        return await _db.Visits.AsNoTracking()
            .Where(v => v.PatientId == pid)
            .OrderByDescending(v => v.VisitDate)
            .Take(200)
            .Select(v => new PortalVisitDto(v.Id, v.VisitDate,
                _db.StaffMembers.Where(s => s.Id == v.DoctorId).Select(s => s.FullName).FirstOrDefault(),
                _db.StaffMembers.Where(s => s.Id == v.DoctorId).SelectMany(s => _db.Departments.Where(d => d.Id == s.DepartmentId).Select(d => d.Name)).FirstOrDefault(),
                v.Diagnosis, v.DiagnosisCode))
            .ToListAsync(ct);
    }
}

public sealed record GetPortalLabResultsQuery : IRequest<IReadOnlyList<PortalLabOrderDto>>;

public sealed class GetPortalLabResultsQueryHandler : IRequestHandler<GetPortalLabResultsQuery, IReadOnlyList<PortalLabOrderDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetPortalLabResultsQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<IReadOnlyList<PortalLabOrderDto>> Handle(GetPortalLabResultsQuery request, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        // Only validated results reach the patient; preliminary values stay with the laboratory and the doctor.
        var orders = await _db.LaboratoryOrders.AsNoTracking()
            .Where(o => o.PatientId == pid && (o.Status == LaboratoryOrderStatus.Validated || o.Status == LaboratoryOrderStatus.Delivered))
            .OrderByDescending(o => o.OrderedAt)
            .Take(100)
            .Select(o => new
            {
                o.Id, o.OrderedAt, o.ValidatedAt,
                Doctor = _db.StaffMembers.Where(s => s.Id == o.ReferringDoctorId).Select(s => s.FullName).FirstOrDefault(),
                Rows = o.Items.SelectMany(i => i.Results.Select(r => new { r.Id, Test = i.DiagnosticTest.Name, r.Value, r.Unit, r.ReferenceRange, r.Flag })).ToList()
            })
            .ToListAsync(ct);
        return orders.Select(o => new PortalLabOrderDto(o.Id, o.OrderedAt, o.ValidatedAt, o.Doctor,
            o.Rows.GroupBy(r => r.Test).Select(g => g.OrderByDescending(r => r.Id).First())   // latest value per test (re-tests)
                .Select(r => new PortalResultRowDto(r.Test, r.Value, r.Unit, r.ReferenceRange, r.Flag.ToString())).ToList())).ToList();
    }
}

public sealed record GetPortalPrescriptionsQuery : IRequest<IReadOnlyList<PortalPrescriptionDto>>;

public sealed class GetPortalPrescriptionsQueryHandler : IRequestHandler<GetPortalPrescriptionsQuery, IReadOnlyList<PortalPrescriptionDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetPortalPrescriptionsQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<IReadOnlyList<PortalPrescriptionDto>> Handle(GetPortalPrescriptionsQuery request, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var list = await _db.Prescriptions.AsNoTracking()
            .Where(x => x.PatientId == pid && x.Status != PrescriptionStatus.Cancelled && x.Items.Any())
            .OrderByDescending(x => x.CreatedAt)
            .Take(100)
            .Select(x => new
            {
                x.Id, x.CreatedAt, x.Status,
                Doctor = x.Doctor != null ? x.Doctor.FullName : null,
                Items = x.Items.OrderBy(i => i.Id).Select(i => new PortalPrescriptionItemDto(i.ProductName, i.Dosage, i.Frequency, i.Duration, i.Quantity, i.Instructions)).ToList()
            })
            .ToListAsync(ct);
        return list.Select(x => new PortalPrescriptionDto(x.Id, x.CreatedAt, x.Doctor, x.Status.ToString(), x.Items)).ToList();
    }
}

public sealed record GetPortalInvoicesQuery : IRequest<IReadOnlyList<PortalInvoiceDto>>;

public sealed class GetPortalInvoicesQueryHandler : IRequestHandler<GetPortalInvoicesQuery, IReadOnlyList<PortalInvoiceDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetPortalInvoicesQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<IReadOnlyList<PortalInvoiceDto>> Handle(GetPortalInvoicesQuery request, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var rows = await _db.Invoices.AsNoTracking()
            .Where(v => v.PatientId == pid && v.Status != InvoiceStatus.Draft && v.Status != InvoiceStatus.Cancelled)
            .OrderByDescending(v => v.InvoiceDate)
            .Take(200)
            .Select(v => new
            {
                v.Id, v.InvoiceNumber, v.InvoiceDate, v.TotalAmount, v.InsurerAmount, v.Status,
                PatientPaid = _db.Payments.Where(p => p.InvoiceId == v.Id && p.InsuranceClaimId == null).Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .ToListAsync(ct);
        return rows.Select(v =>
        {
            var share = v.TotalAmount - v.InsurerAmount;
            return new PortalInvoiceDto(v.Id, v.InvoiceNumber, v.InvoiceDate, v.TotalAmount, v.InsurerAmount, share, v.PatientPaid,
                Math.Max(0, share - v.PatientPaid), v.Status.ToString());
        }).ToList();
    }
}

// ───────────────────────────── documents (ownership first, then the shared PDF query) ─────────────────────────────

public enum PortalDocumentKind { LabReport, Prescription, Invoice }

public sealed record GetPortalDocumentQuery(PortalDocumentKind Kind, int Id) : IRequest<PdfDocumentResult>;

public sealed class GetPortalDocumentQueryHandler : IRequestHandler<GetPortalDocumentQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IMediator _mediator;

    public GetPortalDocumentQueryHandler(IHrmsDbContext db, ICurrentUserService user, IMediator mediator)
    {
        _db = db;
        _user = user;
        _mediator = mediator;
    }

    public async Task<PdfDocumentResult> Handle(GetPortalDocumentQuery r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        // Someone else's id is "not found", never "forbidden": the patient learns nothing about other records.
        var owns = r.Kind switch
        {
            PortalDocumentKind.LabReport => await _db.LaboratoryOrders.AnyAsync(o => o.Id == r.Id && o.PatientId == pid &&
                (o.Status == LaboratoryOrderStatus.Validated || o.Status == LaboratoryOrderStatus.Delivered), ct),
            PortalDocumentKind.Prescription => await _db.Prescriptions.AnyAsync(x => x.Id == r.Id && x.PatientId == pid && x.Status != PrescriptionStatus.Cancelled, ct),
            PortalDocumentKind.Invoice => await _db.Invoices.AnyAsync(v => v.Id == r.Id && v.PatientId == pid &&
                v.Status != InvoiceStatus.Draft && v.Status != InvoiceStatus.Cancelled, ct),
            _ => false
        };
        if (!owns) throw new NotFoundException("Document not found.");

        return r.Kind switch
        {
            PortalDocumentKind.LabReport => await _mediator.Send(new GetLabReportPdfQuery(r.Id), ct),
            PortalDocumentKind.Prescription => await _mediator.Send(new GetPrescriptionPdfQuery(r.Id), ct),
            _ => await _mediator.Send(new GetInvoicePdfQuery(r.Id), ct)
        };
    }
}

// ───────────────────────────── booking ─────────────────────────────

/// <summary>Doctors who can be booked online: active, with a weekly schedule, working in the patient's hospital.</summary>
public sealed record GetPortalDoctorsQuery : IRequest<IReadOnlyList<PortalDoctorDto>>;

public sealed class GetPortalDoctorsQueryHandler : IRequestHandler<GetPortalDoctorsQuery, IReadOnlyList<PortalDoctorDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetPortalDoctorsQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<IReadOnlyList<PortalDoctorDto>> Handle(GetPortalDoctorsQuery request, CancellationToken ct)
    {
        PortalPatient.Require(_user);
        return await PortalBooking.BookableDoctors(_db, _user.HospitalId)
            .OrderBy(s => s.FullName)
            .Select(s => new PortalDoctorDto(s.Id, s.FullName,
                _db.DoctorProfiles.Where(d => d.StaffMemberId == s.Id).Select(d => d.Specialty).FirstOrDefault(),
                _db.Departments.Where(d => d.Id == s.DepartmentId).Select(d => d.Name).FirstOrDefault()))
            .ToListAsync(ct);
    }
}

internal static class PortalBooking
{
    public static IQueryable<StaffMember> BookableDoctors(IHrmsDbContext db, int? hospitalId) =>
        db.StaffMembers.AsNoTracking().Where(s =>
            s.IsActive && s.StaffType == StaffType.Doctor &&
            db.DoctorWeeklyScheduleDays.Any(d => d.StaffMemberId == s.Id) &&
            db.StaffFacilityAssignments.Any(a => a.StaffMemberId == s.Id &&
                db.Facilities.Any(f => f.Id == a.FacilityId && f.HospitalId == hospitalId)));
}

/// <param name="From">First day to show (not before today).</param>
public sealed record GetPortalSlotsQuery(int DoctorId, DateOnly From, int Days = 7) : IRequest<IReadOnlyList<PortalSlotDto>>;

public sealed class GetPortalSlotsQueryHandler : IRequestHandler<GetPortalSlotsQuery, IReadOnlyList<PortalSlotDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    private readonly IMediator _mediator;

    public GetPortalSlotsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, IMediator mediator)
    {
        _db = db;
        _user = user;
        _clock = clock;
        _mediator = mediator;
    }

    public async Task<IReadOnlyList<PortalSlotDto>> Handle(GetPortalSlotsQuery r, CancellationToken ct)
    {
        PortalPatient.Require(_user);
        if (!await PortalBooking.BookableDoctors(_db, _user.HospitalId).AnyAsync(s => s.Id == r.DoctorId, ct))
            throw new NotFoundException("Doctor not found.");

        var now = PortalPatient.LocalNow(_clock);
        var today = DateOnly.FromDateTime(now);
        var from = r.From < today ? today : r.From;
        var to = from.AddDays(Math.Clamp(r.Days, 1, 14) - 1);
        var last = today.AddDays(PortalRules.MaxDaysAhead);
        if (from > last) return [];
        if (to > last) to = last;

        var calendar = await _mediator.Send(new GetDoctorCalendarSlotsByDoctorIdQuery(r.DoctorId,
            from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MinValue)), ct);
        var earliest = now.AddHours(PortalRules.BookAtLeastHoursAhead);
        // Only free future slots, and only their times: who holds the other slots is none of the patient's business.
        return calendar.Days.SelectMany(d => d.Slots)
            .Where(s => s.IsAvailable && s.SlotStart >= earliest)
            .Select(s => new PortalSlotDto(s.SlotStart, s.SlotEnd))
            .ToList();
    }
}

public sealed record BookPortalAppointmentCommand(int DoctorId, DateTime Start, string? Reason) : IRequest<PortalAppointmentDto>;

public sealed class BookPortalAppointmentCommandValidator : AbstractValidator<BookPortalAppointmentCommand>
{
    public BookPortalAppointmentCommandValidator()
    {
        RuleFor(x => x.DoctorId).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

/// <summary>
/// The patient books a free slot; the appointment starts as "Pending" until reception confirms it. The slot is
/// re-checked here (inside the command's transaction), so two patients cannot both take it.
/// </summary>
public sealed class BookPortalAppointmentCommandHandler : IRequestHandler<BookPortalAppointmentCommand, PortalAppointmentDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    private readonly IMediator _mediator;

    public BookPortalAppointmentCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, IMediator mediator)
    {
        _db = db;
        _user = user;
        _clock = clock;
        _mediator = mediator;
    }

    public async Task<PortalAppointmentDto> Handle(BookPortalAppointmentCommand r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var now = PortalPatient.LocalNow(_clock);

        var open = await _db.Appointments.CountAsync(a => a.PatientId == pid && a.ScheduledStart >= now &&
            (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), ct);
        if (open >= PortalRules.MaxOpenAppointments)
            throw new InvalidOperationException($"You already have {open} upcoming appointments. Cancel one or call the reception desk to book more.");

        var day = DateOnly.FromDateTime(r.Start);
        var slots = await _mediator.Send(new GetPortalSlotsQuery(r.DoctorId, day, 1), ct);
        var slot = slots.FirstOrDefault(s => s.Start == r.Start)
                   ?? throw new InvalidOperationException("This time is no longer available. Please choose another one.");

        var dayStart = day.ToDateTime(TimeOnly.MinValue);
        if (await _db.Appointments.AnyAsync(a => a.PatientId == pid && a.DoctorId == r.DoctorId &&
                a.ScheduledStart >= dayStart && a.ScheduledStart < dayStart.AddDays(1) &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), ct))
            throw new InvalidOperationException("You already have an appointment with this doctor on that day.");

        var doctor = await _db.StaffMembers.AsNoTracking().Where(s => s.Id == r.DoctorId)
            .Select(s => new
            {
                s.FullName, s.DepartmentId,
                Department = _db.Departments.Where(d => d.Id == s.DepartmentId).Select(d => d.Name).FirstOrDefault(),
                FacilityId = _db.StaffFacilityAssignments.Where(a => a.StaffMemberId == s.Id &&
                        _db.Facilities.Any(f => f.Id == a.FacilityId && f.HospitalId == _user.HospitalId))
                    .OrderBy(a => a.FacilityId).Select(a => (int?)a.FacilityId).FirstOrDefault()
            })
            .FirstAsync(ct);

        var appointment = new Appointment
        {
            PatientId = pid,
            DoctorId = r.DoctorId,
            DepartmentId = doctor.DepartmentId,
            FacilityId = doctor.FacilityId,
            ScheduledStart = slot.Start,
            ScheduledEnd = slot.End,
            Status = AppointmentStatus.Pending,
            Reason = "Booked online" + (string.IsNullOrWhiteSpace(r.Reason) ? "" : ": " + r.Reason.Trim())
        };
        _db.Appointments.Add(appointment);
        await _db.SaveChangesAsync(ct);

        // Two patients picking the same slot at the same moment: the later one rolls back (the command is transactional).
        var taken = await _db.Appointments.CountAsync(x => x.DoctorId == r.DoctorId && x.ScheduledStart == slot.Start &&
            x.Status != AppointmentStatus.Cancelled && x.Status != AppointmentStatus.NoShow, ct);
        if (taken > 1)
            throw new InvalidOperationException("This time was just taken by someone else. Please choose another one.");

        await HrmsH.Application.Appointments.AppointmentNotices.BookedAsync(_db, appointment, ct);

        return new PortalAppointmentDto(appointment.Id, appointment.ScheduledStart, appointment.ScheduledEnd, doctor.FullName,
            doctor.Department, appointment.Status.ToString(), appointment.Reason,
            appointment.ScheduledStart > now.AddHours(PortalRules.CancelUntilHoursBefore));
    }
}

public sealed record CancelPortalAppointmentCommand(int AppointmentId) : IRequest<Unit>;

public sealed class CancelPortalAppointmentCommandHandler : IRequestHandler<CancelPortalAppointmentCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public CancelPortalAppointmentCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<Unit> Handle(CancelPortalAppointmentCommand r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var a = await _db.Appointments.FirstOrDefaultAsync(x => x.Id == r.AppointmentId && x.PatientId == pid, ct)
                ?? throw new NotFoundException("Appointment not found.");
        if (a.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
            throw new InvalidOperationException("This appointment can no longer be cancelled.");
        if (a.ScheduledStart <= PortalPatient.LocalNow(_clock).AddHours(PortalRules.CancelUntilHoursBefore))
            throw new InvalidOperationException($"Appointments can be cancelled online until {PortalRules.CancelUntilHoursBefore} hours before. Please call the reception desk.");
        a.Status = AppointmentStatus.Cancelled;
        a.StatusReason = Tr.T("Cancelled by the patient online");
        await _db.SaveChangesAsync(ct);
        await HrmsH.Application.Appointments.AppointmentNotices.CancelledAsync(_db, a, ct);
        return Unit.Value;
    }
}

// ───────────────────────────── profile ─────────────────────────────

public sealed record UpdatePortalProfileCommand(string? Phone, string? Email, string? Address) : IRequest<Unit>;

public sealed class UpdatePortalProfileCommandValidator : AbstractValidator<UpdatePortalProfileCommand>
{
    public UpdatePortalProfileCommandValidator()
    {
        RuleFor(x => x.Phone).MaximumLength(50).Matches(@"^[0-9 +()\-/]*$").WithMessage("Use digits, spaces and + ( ) - / only.");
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(500);
    }
}

/// <summary>A patient may keep their contact details current; name, birth date and record number stay with the hospital.</summary>
public sealed class UpdatePortalProfileCommandHandler : IRequestHandler<UpdatePortalProfileCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public UpdatePortalProfileCommandHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<Unit> Handle(UpdatePortalProfileCommand r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var p = await _db.Patients.FirstOrDefaultAsync(x => x.Id == pid, ct) ?? throw new NotFoundException("Patient not found.");
        p.Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim();
        p.Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim();
        p.Address = string.IsNullOrWhiteSpace(r.Address) ? null : r.Address.Trim();
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
