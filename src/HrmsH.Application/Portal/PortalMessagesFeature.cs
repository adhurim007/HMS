using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Messaging;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Portal;

// ───────────────────────────── shared ─────────────────────────────

public sealed record PortalMessageDto(int Id, bool FromPatient, string AuthorName, string Body, DateTime SentAt);

public sealed record PortalThreadDto(int Id, int PatientId, string PatientName, string? MedicalRecordNumber, int? DoctorId, string? DoctorName,
    PortalThreadCategory Category, string Subject, PortalThreadStatus Status, DateTime LastMessageAt, bool Unread, string? LastMessagePreview);

public sealed record PortalThreadDetailDto(PortalThreadDto Thread, IReadOnlyList<PortalMessageDto> Messages);

internal static class PortalThreads
{
    public const int MaxBody = 4000;

    public static IQueryable<PortalThreadDto> Project(IHrmsDbContext db, IQueryable<PortalThread> q, bool forPatient) =>
        q.Select(t => new PortalThreadDto(t.Id, t.PatientId, t.Patient.FullName, forPatient ? null : t.Patient.MedicalRecordNumber, t.DoctorId,
            db.StaffMembers.Where(s => s.Id == t.DoctorId).Select(s => s.FullName).FirstOrDefault(),
            t.Category, t.Subject, t.Status, t.LastMessageAt, forPatient ? t.UnreadByPatient : t.UnreadByStaff,
            t.Messages.OrderByDescending(m => m.SentAt).Select(m => m.Body.Length > 120 ? m.Body.Substring(0, 120) : m.Body).FirstOrDefault()));

    public static async Task<IReadOnlyList<PortalMessageDto>> MessagesAsync(IHrmsDbContext db, int threadId, CancellationToken ct) =>
        await db.PortalMessages.AsNoTracking().Where(m => m.ThreadId == threadId).OrderBy(m => m.SentAt).ThenBy(m => m.Id)
            .Select(m => new PortalMessageDto(m.Id, m.FromPatient, m.AuthorName, m.Body, m.SentAt)).ToListAsync(ct);

    public static bool IsDoctorOnly(ICurrentUserService u) =>
        u.IsInRole(SystemRoles.Doctor) && !(u.IsSuperAdmin || u.IsInRole(SystemRoles.HospitalAdmin) || u.IsInRole(SystemRoles.Manager)
                                            || u.IsInRole(SystemRoles.Reception) || u.IsInRole(SystemRoles.Nurse));

    public static bool IsStaff(ICurrentUserService u) =>
        u.IsSuperAdmin || u.IsInRole(SystemRoles.HospitalAdmin) || u.IsInRole(SystemRoles.Manager) || u.IsInRole(SystemRoles.Reception)
        || u.IsInRole(SystemRoles.Nurse) || u.IsInRole(SystemRoles.Doctor);

    /// <summary>
    /// Threads a staff member may open: the hospital's (query filter). A doctor without a desk role sees only
    /// those addressed to them or to the clinic in general.
    /// </summary>
    public static async Task<IQueryable<PortalThread>> VisibleToStaffAsync(IHrmsDbContext db, ICurrentUserService u, CancellationToken ct)
    {
        if (!IsStaff(u)) throw new ForbiddenAccessException(Tr.T("You cannot read patient messages."));
        var q = db.PortalThreads.AsQueryable();
        if (IsDoctorOnly(u))
        {
            var me = await db.StaffMembers.Where(s => s.UserId == u.UserId).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct);
            q = q.Where(t => t.DoctorId == null || t.DoctorId == me);
        }
        return q;
    }
}

// ───────────────────────────── patient side ─────────────────────────────

public sealed record GetMyPortalThreadsQuery : IRequest<IReadOnlyList<PortalThreadDto>>;

public sealed class GetMyPortalThreadsQueryHandler : IRequestHandler<GetMyPortalThreadsQuery, IReadOnlyList<PortalThreadDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetMyPortalThreadsQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<PortalThreadDto>> Handle(GetMyPortalThreadsQuery r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        return await PortalThreads.Project(_db, _db.PortalThreads.AsNoTracking().Where(t => t.PatientId == pid)
            .OrderByDescending(t => t.LastMessageAt), forPatient: true).ToListAsync(ct);
    }
}

public sealed record GetMyPortalThreadQuery(int Id) : IRequest<PortalThreadDetailDto>;

public sealed class GetMyPortalThreadQueryHandler : IRequestHandler<GetMyPortalThreadQuery, PortalThreadDetailDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetMyPortalThreadQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<PortalThreadDetailDto> Handle(GetMyPortalThreadQuery r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var t = await _db.PortalThreads.FirstOrDefaultAsync(x => x.Id == r.Id && x.PatientId == pid, ct) ?? throw new NotFoundException(Tr.T("Conversation not found."));
        if (t.UnreadByPatient) { t.UnreadByPatient = false; await _db.SaveChangesAsync(ct); }
        var dto = await PortalThreads.Project(_db, _db.PortalThreads.AsNoTracking().Where(x => x.Id == t.Id), forPatient: true).FirstAsync(ct);
        return new PortalThreadDetailDto(dto, await PortalThreads.MessagesAsync(_db, t.Id, ct));
    }
}

public sealed record StartPortalThreadCommand(PortalThreadCategory Category, string Subject, string Body, int? DoctorId) : IRequest<int>;

public sealed class StartPortalThreadCommandValidator : AbstractValidator<StartPortalThreadCommand>
{
    public StartPortalThreadCommandValidator()
    {
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Subject).NotEmpty().WithMessage("Write a subject.").MaximumLength(200);
        RuleFor(x => x.Body).NotEmpty().WithMessage("Write the message.").MaximumLength(PortalThreads.MaxBody);
    }
}

public sealed class StartPortalThreadCommandHandler : IRequestHandler<StartPortalThreadCommand, int>
{
    /// <summary>Open conversations a patient may have at once, so the inbox is not flooded.</summary>
    public const int MaxOpenThreads = 5;

    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public StartPortalThreadCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<int> Handle(StartPortalThreadCommand r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var patient = await _db.Patients.AsNoTracking().Where(p => p.Id == pid).Select(p => new { p.FullName, p.HospitalId }).FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException(Tr.T("Patient not found."));
        var hospitalId = patient.HospitalId ?? _user.HospitalId ?? throw new InvalidOperationException(Tr.T("Choose a hospital first."));
        if (await _db.PortalThreads.CountAsync(t => t.PatientId == pid && t.Status == PortalThreadStatus.Open, ct) >= MaxOpenThreads)
            throw new InvalidOperationException(Tr.F("You can have at most {0} open conversations; continue one of them.", MaxOpenThreads));
        if (r.DoctorId is int doctorId && !await PortalBooking.BookableDoctors(_db, hospitalId).AnyAsync(s => s.Id == doctorId, ct))
            throw new NotFoundException(Tr.T("Doctor not found."));

        var now = _clock.UtcNow;
        var thread = new PortalThread
        {
            HospitalId = hospitalId, PatientId = pid, DoctorId = r.DoctorId, Category = r.Category, Subject = r.Subject.Trim(),
            LastMessageAt = now, UnreadByStaff = true
        };
        thread.Messages.Add(new PortalMessage { FromPatient = true, AuthorUserId = _user.UserId, AuthorName = patient.FullName, Body = r.Body.Trim(), SentAt = now });
        _db.PortalThreads.Add(thread);
        await _db.SaveChangesAsync(ct);
        return thread.Id;
    }
}

public sealed record ReplyPortalThreadCommand(int ThreadId, string Body) : IRequest<PortalMessageDto>;

public sealed class ReplyPortalThreadCommandValidator : AbstractValidator<ReplyPortalThreadCommand>
{
    public ReplyPortalThreadCommandValidator()
    {
        RuleFor(x => x.Body).NotEmpty().WithMessage("Write the message.").MaximumLength(PortalThreads.MaxBody);
    }
}

/// <summary>The patient writes again; a closed conversation opens again.</summary>
public sealed class ReplyPortalThreadCommandHandler : IRequestHandler<ReplyPortalThreadCommand, PortalMessageDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public ReplyPortalThreadCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<PortalMessageDto> Handle(ReplyPortalThreadCommand r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var t = await _db.PortalThreads.Include(x => x.Patient).FirstOrDefaultAsync(x => x.Id == r.ThreadId && x.PatientId == pid, ct)
                ?? throw new NotFoundException(Tr.T("Conversation not found."));
        var now = _clock.UtcNow;
        var m = new PortalMessage { ThreadId = t.Id, FromPatient = true, AuthorUserId = _user.UserId, AuthorName = t.Patient.FullName, Body = r.Body.Trim(), SentAt = now };
        _db.PortalMessages.Add(m);
        t.Status = PortalThreadStatus.Open;
        t.LastMessageAt = now;
        t.UnreadByStaff = true;
        t.UnreadByPatient = false;
        await _db.SaveChangesAsync(ct);
        return new PortalMessageDto(m.Id, true, m.AuthorName, m.Body, m.SentAt);
    }
}

// ───────────────────────────── staff side ─────────────────────────────

public sealed record GetPortalInboxQuery(PortalThreadStatus? Status = PortalThreadStatus.Open, bool UnreadOnly = false, int? PatientId = null)
    : IRequest<IReadOnlyList<PortalThreadDto>>;

public sealed class GetPortalInboxQueryHandler : IRequestHandler<GetPortalInboxQuery, IReadOnlyList<PortalThreadDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetPortalInboxQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<PortalThreadDto>> Handle(GetPortalInboxQuery r, CancellationToken ct)
    {
        var q = (await PortalThreads.VisibleToStaffAsync(_db, _user, ct)).AsNoTracking();
        if (r.Status is PortalThreadStatus s) q = q.Where(t => t.Status == s);
        if (r.UnreadOnly) q = q.Where(t => t.UnreadByStaff);
        if (r.PatientId is int p) q = q.Where(t => t.PatientId == p);
        // Sorted before the projection: SQL cannot sort by a property of a constructed record.
        return await PortalThreads.Project(_db, q.OrderByDescending(t => t.UnreadByStaff).ThenByDescending(t => t.LastMessageAt).Take(300), forPatient: false)
            .ToListAsync(ct);
    }
}

public sealed record GetPortalInboxThreadQuery(int Id) : IRequest<PortalThreadDetailDto>;

public sealed class GetPortalInboxThreadQueryHandler : IRequestHandler<GetPortalInboxThreadQuery, PortalThreadDetailDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetPortalInboxThreadQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<PortalThreadDetailDto> Handle(GetPortalInboxThreadQuery r, CancellationToken ct)
    {
        var t = await (await PortalThreads.VisibleToStaffAsync(_db, _user, ct)).FirstOrDefaultAsync(x => x.Id == r.Id, ct)
                ?? throw new NotFoundException(Tr.T("Conversation not found."));
        if (t.UnreadByStaff) { t.UnreadByStaff = false; await _db.SaveChangesAsync(ct); }
        var dto = await PortalThreads.Project(_db, _db.PortalThreads.AsNoTracking().Where(x => x.Id == t.Id), forPatient: false).FirstAsync(ct);
        return new PortalThreadDetailDto(dto, await PortalThreads.MessagesAsync(_db, t.Id, ct));
    }
}

public sealed record AnswerPortalThreadCommand(int ThreadId, string Body, bool Close = false) : IRequest<PortalMessageDto>;

public sealed class AnswerPortalThreadCommandValidator : AbstractValidator<AnswerPortalThreadCommand>
{
    public AnswerPortalThreadCommandValidator()
    {
        RuleFor(x => x.Body).NotEmpty().WithMessage("Write the message.").MaximumLength(PortalThreads.MaxBody);
    }
}

/// <summary>The clinic answers; the patient is told by e-mail/SMS (per the hospital's templates) that a message is waiting.</summary>
public sealed class AnswerPortalThreadCommandHandler : IRequestHandler<AnswerPortalThreadCommand, PortalMessageDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public AnswerPortalThreadCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<PortalMessageDto> Handle(AnswerPortalThreadCommand r, CancellationToken ct)
    {
        var t = await (await PortalThreads.VisibleToStaffAsync(_db, _user, ct)).FirstOrDefaultAsync(x => x.Id == r.ThreadId, ct)
                ?? throw new NotFoundException(Tr.T("Conversation not found."));
        var author = await _db.StaffMembers.AsNoTracking().Where(s => s.UserId == _user.UserId).Select(s => s.FullName).FirstOrDefaultAsync(ct)
                     ?? _user.UserName ?? "Klinika";
        var now = _clock.UtcNow;
        var m = new PortalMessage { ThreadId = t.Id, FromPatient = false, AuthorUserId = _user.UserId, AuthorName = author, Body = r.Body.Trim(), SentAt = now };
        _db.PortalMessages.Add(m);
        t.LastMessageAt = now;
        t.UnreadByPatient = true;
        t.UnreadByStaff = false;
        t.Status = r.Close ? PortalThreadStatus.Closed : PortalThreadStatus.Open;
        await _db.SaveChangesAsync(ct);

        // One notice per answer would flood a patient in a quick exchange: only when nothing is already waiting unsent.
        var pending = await _db.OutboundMessages.AnyAsync(o => o.Kind == nameof(NotificationKind.PortalMessage) && o.PatientId == t.PatientId
                                                              && o.Status == OutboundMessageStatus.Pending, ct);
        if (!pending)
        {
            await PatientNotifications.QueueAsync(_db, NotificationKind.PortalMessage, t.PatientId, m.Id,
                new Dictionary<string, string?> { ["subject"] = t.Subject }, ct);
            await _db.SaveChangesAsync(ct);
        }
        return new PortalMessageDto(m.Id, false, m.AuthorName, m.Body, m.SentAt);
    }
}

public sealed record SetPortalThreadStatusCommand(int ThreadId, PortalThreadStatus Status) : IRequest;

public sealed class SetPortalThreadStatusCommandHandler : IRequestHandler<SetPortalThreadStatusCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public SetPortalThreadStatusCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task Handle(SetPortalThreadStatusCommand r, CancellationToken ct)
    {
        var t = await (await PortalThreads.VisibleToStaffAsync(_db, _user, ct)).FirstOrDefaultAsync(x => x.Id == r.ThreadId, ct)
                ?? throw new NotFoundException(Tr.T("Conversation not found."));
        t.Status = r.Status;
        if (r.Status == PortalThreadStatus.Closed) t.UnreadByStaff = false;
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Hands the conversation to a doctor (or back to the clinic in general).</summary>
public sealed record AssignPortalThreadCommand(int ThreadId, int? DoctorId) : IRequest;

public sealed class AssignPortalThreadCommandHandler : IRequestHandler<AssignPortalThreadCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public AssignPortalThreadCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task Handle(AssignPortalThreadCommand r, CancellationToken ct)
    {
        var t = await (await PortalThreads.VisibleToStaffAsync(_db, _user, ct)).FirstOrDefaultAsync(x => x.Id == r.ThreadId, ct)
                ?? throw new NotFoundException(Tr.T("Conversation not found."));
        if (r.DoctorId is int d && !await _db.StaffMembers.AnyAsync(s => s.Id == d && s.IsActive && s.StaffType == HrmsH.Domain.Staff.StaffType.Doctor &&
                s.FacilityAssignments.Any(a => _db.Facilities.Any(f => f.Id == a.FacilityId && f.HospitalId == t.HospitalId)), ct))
            throw new NotFoundException(Tr.T("Doctor not found."));
        t.DoctorId = r.DoctorId;
        t.UnreadByStaff = true;
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Doctors of the hospital a conversation can be handed to.</summary>
public sealed record GetPortalAssignableDoctorsQuery : IRequest<IReadOnlyList<PortalDoctorDto>>;

public sealed class GetPortalAssignableDoctorsQueryHandler : IRequestHandler<GetPortalAssignableDoctorsQuery, IReadOnlyList<PortalDoctorDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetPortalAssignableDoctorsQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<PortalDoctorDto>> Handle(GetPortalAssignableDoctorsQuery r, CancellationToken ct)
    {
        await PortalThreads.VisibleToStaffAsync(_db, _user, ct);   // staff only
        var hospitalId = _user.HospitalId;
        return await _db.StaffMembers.AsNoTracking()
            .Where(s => s.IsActive && s.StaffType == HrmsH.Domain.Staff.StaffType.Doctor &&
                        (hospitalId == null || s.FacilityAssignments.Any(a => _db.Facilities.Any(f => f.Id == a.FacilityId && f.HospitalId == hospitalId))))
            .OrderBy(s => s.FullName)
            .Select(s => new PortalDoctorDto(s.Id, s.FullName, null, null)).ToListAsync(ct);
    }
}

public sealed record GetPortalInboxCountQuery : IRequest<int>;

public sealed class GetPortalInboxCountQueryHandler : IRequestHandler<GetPortalInboxCountQuery, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetPortalInboxCountQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<int> Handle(GetPortalInboxCountQuery r, CancellationToken ct) =>
        await (await PortalThreads.VisibleToStaffAsync(_db, _user, ct)).CountAsync(t => t.UnreadByStaff && t.Status == PortalThreadStatus.Open, ct);
}

// ───────────────────────────── family access ─────────────────────────────

public sealed record PortalFamilyMemberDto(int PatientId, string FullName, string MedicalRecordNumber, DateTime? DateOfBirth, string Relationship, bool IsSelf);

/// <summary>The signed-in patient and the people whose records they may open.</summary>
public sealed record GetPortalFamilyQuery(int AccountPatientId) : IRequest<IReadOnlyList<PortalFamilyMemberDto>>;

public sealed class GetPortalFamilyQueryHandler : IRequestHandler<GetPortalFamilyQuery, IReadOnlyList<PortalFamilyMemberDto>>
{
    private readonly IHrmsDbContext _db;
    public GetPortalFamilyQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<PortalFamilyMemberDto>> Handle(GetPortalFamilyQuery r, CancellationToken ct)
    {
        var self = await _db.Patients.AsNoTracking().Where(p => p.Id == r.AccountPatientId)
            .Select(p => new PortalFamilyMemberDto(p.Id, p.FullName, p.MedicalRecordNumber, p.DateOfBirth, "", true)).FirstOrDefaultAsync(ct);
        var dependents = await _db.PortalFamilyLinks.AsNoTracking()
            .Where(l => l.GuardianPatientId == r.AccountPatientId && l.RevokedAt == null)
            .Join(_db.Patients, l => l.DependentPatientId, p => p.Id, (l, p) => new { l, p })
            .OrderBy(x => x.p.FullName)
            .Select(x => new PortalFamilyMemberDto(x.p.Id, x.p.FullName, x.p.MedicalRecordNumber, x.p.DateOfBirth, x.l.Relationship, false)).ToListAsync(ct);
        return self is null ? dependents : [self, .. dependents];
    }
}

public static class PortalFamily
{
    /// <summary>True when the account patient may act for the given patient (themselves, or an active link).</summary>
    public static async Task<bool> MayActForAsync(IHrmsDbContext db, int accountPatientId, int patientId, CancellationToken ct) =>
        accountPatientId == patientId ||
        await db.PortalFamilyLinks.IgnoreQueryFilters().AnyAsync(l => !l.IsDeleted && l.GuardianPatientId == accountPatientId
                                                                       && l.DependentPatientId == patientId && l.RevokedAt == null, ct);
}

public sealed record FamilyLinkDto(int Id, int GuardianPatientId, string GuardianName, string GuardianMrn, int DependentPatientId, string DependentName,
    string DependentMrn, string Relationship, DateTime CreatedAt, string? CreatedBy);

/// <summary>Staff: links where the patient is the guardian or the dependent.</summary>
public sealed record GetFamilyLinksQuery(int PatientId) : IRequest<IReadOnlyList<FamilyLinkDto>>;

public sealed class GetFamilyLinksQueryHandler : IRequestHandler<GetFamilyLinksQuery, IReadOnlyList<FamilyLinkDto>>
{
    private readonly IHrmsDbContext _db;
    public GetFamilyLinksQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<FamilyLinkDto>> Handle(GetFamilyLinksQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException(Tr.T("Patient not found."));
        return await _db.PortalFamilyLinks.AsNoTracking()
            .Where(l => l.RevokedAt == null && (l.GuardianPatientId == r.PatientId || l.DependentPatientId == r.PatientId))
            .Join(_db.Patients, l => l.GuardianPatientId, g => g.Id, (l, g) => new { l, g })
            .Join(_db.Patients, x => x.l.DependentPatientId, d => d.Id, (x, d) => new FamilyLinkDto(x.l.Id, x.g.Id, x.g.FullName, x.g.MedicalRecordNumber,
                d.Id, d.FullName, d.MedicalRecordNumber, x.l.Relationship, x.l.CreatedAt, x.l.CreatedBy))
            .ToListAsync(ct);
    }
}

public sealed record AddFamilyLinkCommand(int GuardianPatientId, string DependentMedicalRecordNumber, string Relationship) : IRequest<FamilyLinkDto>;

public sealed class AddFamilyLinkCommandValidator : AbstractValidator<AddFamilyLinkCommand>
{
    public AddFamilyLinkCommandValidator()
    {
        RuleFor(x => x.DependentMedicalRecordNumber).NotEmpty().WithMessage("Write the record number of the family member.");
        RuleFor(x => x.Relationship).NotEmpty().WithMessage("Write the relationship (e.g. mother, guardian).").MaximumLength(50);
    }
}

public sealed class AddFamilyLinkCommandHandler : IRequestHandler<AddFamilyLinkCommand, FamilyLinkDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IMediator _mediator;
    public AddFamilyLinkCommandHandler(IHrmsDbContext db, IMediator mediator) { _db = db; _mediator = mediator; }

    public async Task<FamilyLinkDto> Handle(AddFamilyLinkCommand r, CancellationToken ct)
    {
        var guardian = await _db.Patients.AsNoTracking().Where(p => p.Id == r.GuardianPatientId).Select(p => new { p.Id, p.HospitalId }).FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException(Tr.T("Patient not found."));
        var mrn = r.DependentMedicalRecordNumber.Trim();
        var dependent = await _db.Patients.AsNoTracking().Where(p => p.MedicalRecordNumber == mrn).Select(p => new { p.Id, p.HospitalId }).FirstOrDefaultAsync(ct)
                        ?? throw new NotFoundException(Tr.T("No patient with this record number."));
        if (dependent.Id == guardian.Id) throw new InvalidOperationException(Tr.T("A patient cannot be linked to themselves."));
        if (dependent.HospitalId != guardian.HospitalId) throw new NotFoundException(Tr.T("No patient with this record number."));
        if (await _db.PortalFamilyLinks.AnyAsync(l => l.GuardianPatientId == guardian.Id && l.DependentPatientId == dependent.Id && l.RevokedAt == null, ct))
            throw new InvalidOperationException(Tr.T("This family member is already linked."));
        if (await _db.PortalFamilyLinks.CountAsync(l => l.GuardianPatientId == guardian.Id && l.RevokedAt == null, ct) >= 10)
            throw new InvalidOperationException(Tr.T("At most 10 family members can be linked to one account."));

        if (guardian.HospitalId is not int hospitalId) throw new InvalidOperationException(Tr.T("Choose a hospital first."));
        _db.PortalFamilyLinks.Add(new PortalFamilyLink
        {
            HospitalId = hospitalId, GuardianPatientId = guardian.Id, DependentPatientId = dependent.Id, Relationship = r.Relationship.Trim()
        });
        await _db.SaveChangesAsync(ct);
        var links = await _mediator.Send(new GetFamilyLinksQuery(guardian.Id), ct);
        return links.First(l => l.DependentPatientId == dependent.Id && l.GuardianPatientId == guardian.Id);
    }
}

public sealed record RevokeFamilyLinkCommand(int Id, int? PatientId = null) : IRequest;

public sealed class RevokeFamilyLinkCommandHandler : IRequestHandler<RevokeFamilyLinkCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public RevokeFamilyLinkCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task Handle(RevokeFamilyLinkCommand r, CancellationToken ct)
    {
        var l = await _db.PortalFamilyLinks.FirstOrDefaultAsync(x => x.Id == r.Id && x.RevokedAt == null &&
                    (r.PatientId == null || x.GuardianPatientId == r.PatientId || x.DependentPatientId == r.PatientId), ct)
                ?? throw new NotFoundException(Tr.T("Link not found."));
        l.RevokedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}

// ───────────────────────────── portal notifications ─────────────────────────────

public enum PortalNoticeKind { Message = 0, Result = 1, Appointment = 2, Invoice = 3 }

public sealed record PortalNoticeDto(PortalNoticeKind Kind, string Title, DateTime At, string Link, int? RelatedId);

/// <summary>
/// What is waiting for the patient: unread answers, results of the last 14 days, appointments in the next 48 hours
/// and unpaid invoices. Computed each time, so nothing has to be cleaned up.
/// </summary>
public sealed record GetPortalNoticesQuery : IRequest<IReadOnlyList<PortalNoticeDto>>;

public sealed class GetPortalNoticesQueryHandler : IRequestHandler<GetPortalNoticesQuery, IReadOnlyList<PortalNoticeDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    private readonly IMediator _mediator;
    public GetPortalNoticesQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, IMediator mediator)
    { _db = db; _user = user; _clock = clock; _mediator = mediator; }

    public async Task<IReadOnlyList<PortalNoticeDto>> Handle(GetPortalNoticesQuery r, CancellationToken ct)
    {
        var pid = PortalPatient.Require(_user);
        var list = new List<PortalNoticeDto>();

        list.AddRange(await _db.PortalThreads.AsNoTracking().Where(t => t.PatientId == pid && t.UnreadByPatient)
            .Select(t => new PortalNoticeDto(PortalNoticeKind.Message, t.Subject, t.LastMessageAt, "/portal/messages", t.Id)).ToListAsync(ct));

        var since = _clock.UtcNow.AddDays(-14);
        list.AddRange(await _db.LaboratoryOrders.AsNoTracking()
            .Where(o => o.PatientId == pid && o.ValidatedAt >= since && (o.Status == LaboratoryOrderStatus.Validated || o.Status == LaboratoryOrderStatus.Delivered))
            .Select(o => new PortalNoticeDto(PortalNoticeKind.Result, "LAB-" + o.Id, o.ValidatedAt!.Value, "/portal/results", o.Id)).ToListAsync(ct));

        var now = PortalPatient.LocalNow(_clock);
        var appointments = await _mediator.Send(new GetPortalAppointmentsQuery(), ct);
        list.AddRange(appointments.Where(a => a.Start >= now && a.Start <= now.AddHours(48) && a.Status is "Pending" or "Confirmed")
            .Select(a => new PortalNoticeDto(PortalNoticeKind.Appointment, a.Doctor ?? a.Department ?? "", a.Start, "/portal/appointments", a.Id)));

        var invoices = await _mediator.Send(new GetPortalInvoicesQuery(), ct);
        list.AddRange(invoices.Where(i => i.Balance > 0)
            .Select(i => new PortalNoticeDto(PortalNoticeKind.Invoice, i.Number, i.Date, "/portal/documents", i.Id)));

        return list.OrderBy(n => n.Kind).ThenByDescending(n => n.At).ToList();
    }
}
