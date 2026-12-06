using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Diagnostics.Laboratory;

// Critical (panic) laboratory values: an alert is raised the moment such a result is entered, shown to the
// ordering doctor at once, and stays open until someone records that the doctor knows. The laboratory sees
// every open alert and is reminded of the ones nobody has confirmed after a few minutes, so it can phone.

public sealed class LabCriticalAlertDto
{
    public int Id { get; init; }
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string? MedicalRecordNumber { get; init; }
    public int LaboratoryOrderId { get; init; }
    public string TestName { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string? Unit { get; init; }
    public string? ReferenceRange { get; init; }
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public DateTime RaisedAt { get; init; }
    public DateTime? AcknowledgedAt { get; init; }
    public string? AcknowledgedByName { get; init; }
    public CriticalAlertChannel? Channel { get; init; }
    public string? CommunicatedTo { get; init; }
    public string? Note { get; init; }
    /// <summary>The current user is the doctor the alert is addressed to.</summary>
    public bool IsMine { get; init; }
    /// <summary>Open longer than <see cref="LabCriticalAlerts.EscalateAfter"/>, or without a doctor: the laboratory should phone.</summary>
    public bool NeedsCall { get; init; }
}

public static class LabCriticalAlerts
{
    public const string EmailKind = "LabCriticalValue";
    public static readonly TimeSpan EscalateAfter = TimeSpan.FromMinutes(15);

    private static readonly string[] LabSideRoles = ["SuperAdmin", "HospitalAdmin", "Manager", "Laboratory", "Laboratori"];

    /// <summary>Laboratory and administrators see and confirm every alert; a doctor only the ones addressed to them.</summary>
    public static bool IsLabSide(ICurrentUserService user) => user.IsSuperAdmin || LabSideRoles.Any(user.IsInRole);

    public static async Task<int?> StaffIdAsync(IHrmsDbContext db, ICurrentUserService user, CancellationToken ct) =>
        user.UserId is { } uid
            ? await db.StaffMembers.AsNoTracking().Where(s => s.UserId == uid).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct)
            : null;

    /// <summary>
    /// Keeps the alert in step with a result that was just entered or corrected (called before saving):
    /// a new critical value raises an alert and e-mails the doctor; a value corrected before anyone acted withdraws it.
    /// </summary>
    internal static async Task SyncAsync(IHrmsDbContext db, IDateTime clock, LaboratoryOrder order, LaboratoryOrderItem item,
        LaboratoryResult result, CancellationToken ct)
    {
        var earlier = result.Id == 0
            ? []
            : await db.LabCriticalAlerts.Where(a => a.LaboratoryResultId == result.Id).ToListAsync(ct);
        var open = earlier.FirstOrDefault(a => a.AcknowledgedAt == null);

        if (result.Flag != LaboratoryResultFlag.Critical)
        {
            if (open is not null) open.IsDeleted = true;
            return;
        }
        if (open is not null)
        {
            open.Value = result.Value;
            open.Unit = result.Unit;
            open.ReferenceRange = result.ReferenceRange;
            return;
        }
        // Already confirmed for this very value: entering it again does not alarm the doctor twice.
        if (earlier.Any(a => a.Value == result.Value)) return;

        var doctorId = order.ReferringDoctorId;
        if (doctorId is null && order.VisitId is { } visitId)
            doctorId = await db.Visits.Where(v => v.Id == visitId).Select(v => v.DoctorId).FirstOrDefaultAsync(ct);

        db.LabCriticalAlerts.Add(new LabCriticalAlert
        {
            PatientId = order.PatientId,
            LaboratoryOrderId = order.Id,
            LaboratoryResult = result,
            DoctorId = doctorId,
            TestName = item.DiagnosticTest?.Name ?? $"#{item.DiagnosticTestId}",
            Value = result.Value,
            Unit = result.Unit,
            ReferenceRange = result.ReferenceRange,
            RaisedAt = clock.UtcNow,
        });

        if (doctorId is null) return;
        var email = await db.StaffMembers.Where(s => s.Id == doctorId).Select(s => s.Email).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(email)) return;
        // No patient details in the e-mail: they stay inside the system.
        db.OutboundMessages.Add(new OutboundMessage
        {
            Channel = MessageChannel.Email,
            Recipient = email.Trim(),
            Subject = "Vlerë kritike laboratorike",
            Body = "Një analizë e porositur nga ju ka dalë me vlerë kritike.\n\n" +
                   "Hapeni sistemin për ta parë rezultatin dhe për të konfirmuar që e keni marrë.",
            Kind = EmailKind,
            RelatedId = order.Id,
            PatientId = order.PatientId,
            Status = OutboundMessageStatus.Pending,
        });
    }

    internal static IQueryable<LabCriticalAlertDto> Project(IHrmsDbContext db, IQueryable<LabCriticalAlert> q, int? myStaffId, DateTime escalateBefore) =>
        q.Select(a => new LabCriticalAlertDto
        {
            Id = a.Id,
            PatientId = a.PatientId,
            PatientName = db.Patients.Where(p => p.Id == a.PatientId).Select(p => p.FullName).FirstOrDefault() ?? "",
            MedicalRecordNumber = db.Patients.Where(p => p.Id == a.PatientId).Select(p => p.MedicalRecordNumber).FirstOrDefault(),
            LaboratoryOrderId = a.LaboratoryOrderId,
            TestName = a.TestName,
            Value = a.Value,
            Unit = a.Unit,
            ReferenceRange = a.ReferenceRange,
            DoctorId = a.DoctorId,
            DoctorName = db.StaffMembers.Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefault(),
            RaisedAt = a.RaisedAt,
            AcknowledgedAt = a.AcknowledgedAt,
            AcknowledgedByName = a.AcknowledgedByName,
            Channel = a.Channel,
            CommunicatedTo = a.CommunicatedTo,
            Note = a.Note,
            IsMine = myStaffId != null && a.DoctorId == myStaffId,
            NeedsCall = a.AcknowledgedAt == null && (a.DoctorId == null || a.RaisedAt <= escalateBefore),
        });
}

// ───────────────────────────── list ─────────────────────────────

/// <param name="OpenOnly">Only alerts nobody has confirmed yet.</param>
/// <param name="Days">How far back confirmed alerts go (1–90).</param>
public sealed record GetLabCriticalAlertsQuery(bool OpenOnly = true, int Days = 7) : IRequest<IReadOnlyList<LabCriticalAlertDto>>;

public sealed class GetLabCriticalAlertsQueryHandler : IRequestHandler<GetLabCriticalAlertsQuery, IReadOnlyList<LabCriticalAlertDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetLabCriticalAlertsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<IReadOnlyList<LabCriticalAlertDto>> Handle(GetLabCriticalAlertsQuery r, CancellationToken ct)
    {
        var now = _clock.UtcNow;
        var myStaffId = await LabCriticalAlerts.StaffIdAsync(_db, _user, ct);
        var q = _db.LabCriticalAlerts.AsNoTracking();
        if (!LabCriticalAlerts.IsLabSide(_user))
        {
            if (myStaffId is null) return [];
            q = q.Where(a => a.DoctorId == myStaffId);
        }
        if (r.OpenOnly) q = q.Where(a => a.AcknowledgedAt == null);
        else
        {
            var since = now.AddDays(-Math.Clamp(r.Days, 1, 90));
            q = q.Where(a => a.AcknowledgedAt == null || a.RaisedAt >= since);
        }

        return await LabCriticalAlerts.Project(_db, q, myStaffId, now - LabCriticalAlerts.EscalateAfter)
            .OrderBy(a => a.AcknowledgedAt != null)
            .ThenByDescending(a => a.RaisedAt)
            .Take(300)
            .ToListAsync(ct);
    }
}

/// <summary>
/// What the banner on every page shows: a doctor's own open alerts, and for the laboratory and administrators
/// the open alerts nobody confirmed in time or that have no doctor.
/// </summary>
public sealed record GetMyLabCriticalAlertsQuery : IRequest<IReadOnlyList<LabCriticalAlertDto>>;

public sealed class GetMyLabCriticalAlertsQueryHandler : IRequestHandler<GetMyLabCriticalAlertsQuery, IReadOnlyList<LabCriticalAlertDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetMyLabCriticalAlertsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<IReadOnlyList<LabCriticalAlertDto>> Handle(GetMyLabCriticalAlertsQuery r, CancellationToken ct)
    {
        var escalateBefore = _clock.UtcNow - LabCriticalAlerts.EscalateAfter;
        var myStaffId = await LabCriticalAlerts.StaffIdAsync(_db, _user, ct);
        var labSide = LabCriticalAlerts.IsLabSide(_user);
        if (myStaffId is null && !labSide) return [];

        var q = _db.LabCriticalAlerts.AsNoTracking().Where(a => a.AcknowledgedAt == null &&
            ((myStaffId != null && a.DoctorId == myStaffId) || (labSide && (a.DoctorId == null || a.RaisedAt <= escalateBefore))));

        return await LabCriticalAlerts.Project(_db, q, myStaffId, escalateBefore)
            .OrderBy(a => a.RaisedAt)
            .Take(20)
            .ToListAsync(ct);
    }
}

// ───────────────────────────── acknowledge ─────────────────────────────

/// <param name="Channel">InApp: the doctor confirms in the system. Phone / InPerson: someone records that the doctor was told.</param>
/// <param name="CommunicatedTo">For Phone / InPerson: who received the value (the doctor read it back).</param>
public sealed record AcknowledgeLabCriticalAlertCommand(int Id, CriticalAlertChannel Channel, string? CommunicatedTo, string? Note)
    : IRequest<LabCriticalAlertDto>;

public sealed class AcknowledgeLabCriticalAlertCommandValidator : AbstractValidator<AcknowledgeLabCriticalAlertCommand>
{
    public AcknowledgeLabCriticalAlertCommandValidator()
    {
        RuleFor(x => x.Channel).IsInEnum();
        RuleFor(x => x.CommunicatedTo).NotEmpty().When(x => x.Channel != CriticalAlertChannel.InApp)
            .WithMessage("Write who received the critical value.");
        RuleFor(x => x.CommunicatedTo).MaximumLength(200);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class AcknowledgeLabCriticalAlertCommandHandler : IRequestHandler<AcknowledgeLabCriticalAlertCommand, LabCriticalAlertDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public AcknowledgeLabCriticalAlertCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<LabCriticalAlertDto> Handle(AcknowledgeLabCriticalAlertCommand r, CancellationToken ct)
    {
        var alert = await _db.LabCriticalAlerts.FirstOrDefaultAsync(a => a.Id == r.Id, ct)
                    ?? throw new NotFoundException("Critical value alert not found.");
        if (alert.AcknowledgedAt is not null) throw new InvalidOperationException("This critical value was already confirmed.");

        var myStaffId = await LabCriticalAlerts.StaffIdAsync(_db, _user, ct);
        var mine = myStaffId is not null && alert.DoctorId == myStaffId;
        if (!mine && !LabCriticalAlerts.IsLabSide(_user))
            throw new ForbiddenAccessException("Only the ordering doctor or the laboratory can confirm this critical value.");
        if (r.Channel == CriticalAlertChannel.InApp && !mine)
            throw new InvalidOperationException("Only the ordering doctor confirms in the system; record a phone call or a personal handover instead.");

        alert.AcknowledgedAt = _clock.UtcNow;
        alert.AcknowledgedByUserId = _user.UserId;
        alert.AcknowledgedByName = _user.UserName;
        alert.Channel = r.Channel;
        alert.CommunicatedTo = string.IsNullOrWhiteSpace(r.CommunicatedTo) ? null : r.CommunicatedTo.Trim();
        alert.Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await _db.SaveChangesAsync(ct);

        return await LabCriticalAlerts.Project(_db, _db.LabCriticalAlerts.AsNoTracking().Where(a => a.Id == alert.Id), myStaffId,
            _clock.UtcNow - LabCriticalAlerts.EscalateAfter).SingleAsync(ct);
    }
}
