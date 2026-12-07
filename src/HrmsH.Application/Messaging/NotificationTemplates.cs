using System.Text.RegularExpressions;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Messaging;

// ───────────────────────────── catalogue ─────────────────────────────

/// <summary>Built-in texts, placeholders and rendering of patient notifications.</summary>
public static class NotificationCatalog
{
    public const int SmsMaxLength = 480;   // three SMS segments
    public const int EmailMaxLength = 4000;

    public sealed record Default(string? Subject, string Body, bool Active);

    private static readonly string[] Common = ["patient", "hospital", "hospitalPhone"];

    public static IReadOnlyList<string> Placeholders(NotificationKind kind) => kind switch
    {
        NotificationKind.AppointmentReminder or NotificationKind.AppointmentBooked or NotificationKind.AppointmentCancelled => [.. Common, "date", "time", "doctor", "facility", "address"],
        NotificationKind.ResultReady => [.. Common, "orderNumber", "date"],
        NotificationKind.InvoiceIssued => [.. Common, "invoiceNumber", "amount", "date"],
        NotificationKind.PortalMessage => [.. Common, "subject"],
        _ => Common
    };

    /// <summary>The appointment e-mail is on by default (as before); everything else is switched on by the hospital.</summary>
    public static Default DefaultFor(NotificationKind kind, MessageChannel channel) => (kind, channel) switch
    {
        (NotificationKind.AppointmentReminder, MessageChannel.Email) => new(
            "Kujtesë për terminin tuaj nesër",
            "I/E nderuar {{patient}},\n\nJu kujtojmë se keni termin {{date}} në {{time}}.\nMjeku: {{doctor}}\nVendi: {{facility}} {{address}}\n\n" +
            "Nëse nuk mund të vini, ju lutemi na njoftoni për ta anuluar ose zhvendosur terminin.\n\nFaleminderit.\n{{hospital}}",
            true),
        (NotificationKind.AppointmentReminder, MessageChannel.Sms) => new(null,
            "{{hospital}}: Kujtese per terminin tuaj neser {{date}} ne {{time}}. Per anulim: {{hospitalPhone}}", false),
        (NotificationKind.AppointmentBooked, MessageChannel.Email) => new(
            "Termini juaj: {{date}}, {{time}}",
            "I/E nderuar {{patient}},\n\nTermini juaj është {{date}} në {{time}}.\nMjeku: {{doctor}}\nVendi: {{facility}} {{address}}\n\n" +
            "Për ndryshim ose anulim: {{hospitalPhone}}.\n\nFaleminderit.\n{{hospital}}",
            false),
        (NotificationKind.AppointmentBooked, MessageChannel.Sms) => new(null,
            "{{hospital}}: Termini juaj eshte {{date}} ne {{time}}. Per anulim: {{hospitalPhone}}", false),
        (NotificationKind.AppointmentCancelled, MessageChannel.Email) => new(
            "Termini juaj u anulua",
            "I/E nderuar {{patient}},\n\nTermini juaj {{date}} në {{time}} u anulua. Për një termin të ri: {{hospitalPhone}}.\n\nFaleminderit.\n{{hospital}}",
            false),
        (NotificationKind.AppointmentCancelled, MessageChannel.Sms) => new(null,
            "{{hospital}}: Termini juaj {{date}} ne {{time}} u anulua. Info: {{hospitalPhone}}", false),
        (NotificationKind.ResultReady, MessageChannel.Email) => new(
            "Rezultatet tuaja janë gati",
            "I/E nderuar {{patient}},\n\nRezultatet e analizave (porosia {{orderNumber}}, {{date}}) janë gati. " +
            "Mund t'i shihni në portalin e pacientit ose t'i merrni në klinikë.\n\nFaleminderit.\n{{hospital}}",
            false),
        (NotificationKind.ResultReady, MessageChannel.Sms) => new(null,
            "{{hospital}}: Rezultatet tuaja (porosia {{orderNumber}}) jane gati. Info: {{hospitalPhone}}", false),
        (NotificationKind.InvoiceIssued, MessageChannel.Email) => new(
            "Fatura {{invoiceNumber}}",
            "I/E nderuar {{patient}},\n\nËshtë lëshuar fatura {{invoiceNumber}} më {{date}}, në vlerë {{amount}} €.\n\nFaleminderit.\n{{hospital}}",
            false),
        (NotificationKind.InvoiceIssued, MessageChannel.Sms) => new(null,
            "{{hospital}}: Fatura {{invoiceNumber}} ne vlere {{amount}} EUR. Info: {{hospitalPhone}}", false),
        // Says only that a message is waiting; the content stays in the portal.
        (NotificationKind.PortalMessage, MessageChannel.Email) => new(
            "Keni një mesazh të ri nga {{hospital}}",
            "I/E nderuar {{patient}},\n\nKeni një përgjigje të re në portalin e pacientit, te biseda \"{{subject}}\". " +
            "Hyni në portal për ta lexuar.\n\nFaleminderit.\n{{hospital}}",
            true),
        (NotificationKind.PortalMessage, MessageChannel.Sms) => new(null,
            "{{hospital}}: Keni nje mesazh te ri ne portalin e pacientit.", false),
        _ => new(null, "", false)
    };

    private static readonly Regex Token = new(@"\{\{\s*([A-Za-z]+)\s*\}\}", RegexOptions.Compiled);

    public static IReadOnlyList<string> UnknownPlaceholders(NotificationKind kind, params string?[] texts)
    {
        var allowed = Placeholders(kind);
        return texts.Where(t => t is not null)
            .SelectMany(t => Token.Matches(t!).Select(m => m.Groups[1].Value))
            .Where(n => !allowed.Contains(n, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Fills the placeholders; a missing value becomes empty and the leftover spacing is tidied.</summary>
    public static string Render(string text, IReadOnlyDictionary<string, string?> values)
    {
        var filled = Token.Replace(text, m =>
            values.FirstOrDefault(kv => string.Equals(kv.Key, m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).Value ?? "");
        return string.Join('\n', filled.Split('\n').Select(l => Regex.Replace(l, "[ \t]{2,}", " ").TrimEnd()));
    }

    public static IReadOnlyDictionary<string, string?> Sample(NotificationKind kind) => new Dictionary<string, string?>
    {
        ["patient"] = "Arta Krasniqi", ["hospital"] = "Klinika", ["hospitalPhone"] = "+383 44 000 000",
        ["date"] = "e martë, 1 dhjetor 2026", ["time"] = "09:30", ["doctor"] = "Dr. Besnik Hoxha", ["facility"] = "Qendra", ["address"] = "Rr. Nëna Terezë 1",
        ["orderNumber"] = "LAB-000123", ["invoiceNumber"] = "INV-000045", ["amount"] = "35.00", ["subject"] = "Pyetje për rezultatet"
    };

    /// <summary>Digits with an optional leading +; null when it does not look like a phone number.</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var s = Regex.Replace(phone.Trim(), @"[\s\-().]", "");
        if (s.StartsWith("00")) s = "+" + s[2..];
        return Regex.IsMatch(s, @"^\+?[0-9]{6,15}$") ? s : null;
    }
}

/// <summary>Writes patient notifications to the outbox using the hospital's texts. The caller saves.</summary>
public static class PatientNotifications
{
    public static async Task<int> QueueAsync(IHrmsDbContext db, NotificationKind kind, int patientId, int? relatedId,
        IDictionary<string, string?> values, CancellationToken ct)
    {
        var patient = await db.Patients.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == patientId && !p.IsDeleted)
            .Select(p => new { p.FullName, p.Email, p.Phone, p.HospitalId }).FirstOrDefaultAsync(ct);
        if (patient is null) return 0;

        var hospital = await db.Hospitals.IgnoreQueryFilters().AsNoTracking().Where(h => h.Id == patient.HospitalId)
            .Select(h => new { h.Name, h.Phone }).FirstOrDefaultAsync(ct);
        var custom = await db.NotificationTemplates.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.HospitalId == patient.HospitalId && t.Kind == kind && !t.IsDeleted).ToListAsync(ct);
        var kindName = kind.ToString();
        var already = relatedId is null ? [] : await db.OutboundMessages.AsNoTracking()
            .Where(m => m.Kind == kindName && m.RelatedId == relatedId && m.PatientId == patientId)
            .Select(m => m.Channel).ToListAsync(ct);

        var all = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase)
        {
            ["patient"] = patient.FullName, ["hospital"] = hospital?.Name, ["hospitalPhone"] = hospital?.Phone
        };

        var count = 0;
        foreach (var channel in new[] { MessageChannel.Email, MessageChannel.Sms })
        {
            if (already.Contains(channel)) continue;
            var stored = custom.FirstOrDefault(t => t.Channel == channel);
            var fallback = NotificationCatalog.DefaultFor(kind, channel);
            if (!(stored?.IsActive ?? fallback.Active)) continue;

            var recipient = channel == MessageChannel.Email
                ? (string.IsNullOrWhiteSpace(patient.Email) ? null : patient.Email.Trim())
                : NotificationCatalog.NormalizePhone(patient.Phone);
            if (recipient is null) continue;

            var body = NotificationCatalog.Render(stored?.Body ?? fallback.Body, all);
            var subject = NotificationCatalog.Render(stored?.Subject ?? fallback.Subject ?? kindName, all);
            db.OutboundMessages.Add(new OutboundMessage
            {
                Channel = channel, Recipient = recipient, Subject = subject.Length > 200 ? subject[..200] : subject,
                Body = channel == MessageChannel.Sms && body.Length > NotificationCatalog.SmsMaxLength ? body[..NotificationCatalog.SmsMaxLength] : body,
                Kind = kindName, RelatedId = relatedId, PatientId = patientId, Status = OutboundMessageStatus.Pending
            });
            count++;
        }
        return count;
    }
}

// ───────────────────────────── management ─────────────────────────────

internal static class TemplateRules
{
    public static void EnsureManager(ICurrentUserService u)
    {
        if (!(u.IsSuperAdmin || u.IsInRole(SystemRoles.HospitalAdmin) || u.IsInRole(SystemRoles.Manager)))
            throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
    }

    public static int HospitalOf(ICurrentUserService u) =>
        u.HospitalId ?? throw new InvalidOperationException(Tr.T("Choose a hospital first."));
}

public sealed record NotificationTemplateDto(NotificationKind Kind, MessageChannel Channel, string? Subject, string Body, bool IsActive,
    bool IsCustom, IReadOnlyList<string> Placeholders, int MaxLength);

public sealed record GetNotificationTemplatesQuery : IRequest<IReadOnlyList<NotificationTemplateDto>>;

public sealed class GetNotificationTemplatesQueryHandler : IRequestHandler<GetNotificationTemplatesQuery, IReadOnlyList<NotificationTemplateDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetNotificationTemplatesQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<IReadOnlyList<NotificationTemplateDto>> Handle(GetNotificationTemplatesQuery r, CancellationToken ct)
    {
        TemplateRules.EnsureManager(_user);
        var hospitalId = TemplateRules.HospitalOf(_user);
        var stored = await _db.NotificationTemplates.AsNoTracking().Where(t => t.HospitalId == hospitalId).ToListAsync(ct);
        var list = new List<NotificationTemplateDto>();
        foreach (var kind in Enum.GetValues<NotificationKind>())
        foreach (var channel in new[] { MessageChannel.Email, MessageChannel.Sms })
        {
            var s = stored.FirstOrDefault(t => t.Kind == kind && t.Channel == channel);
            var d = NotificationCatalog.DefaultFor(kind, channel);
            list.Add(new NotificationTemplateDto(kind, channel, channel == MessageChannel.Email ? s?.Subject ?? d.Subject : null, s?.Body ?? d.Body,
                s?.IsActive ?? d.Active, s is not null, NotificationCatalog.Placeholders(kind),
                channel == MessageChannel.Sms ? NotificationCatalog.SmsMaxLength : NotificationCatalog.EmailMaxLength));
        }
        return list;
    }
}

public sealed record SaveNotificationTemplateCommand(NotificationKind Kind, MessageChannel Channel, string? Subject, string Body, bool IsActive)
    : IRequest<NotificationTemplateDto>;

public sealed class SaveNotificationTemplateCommandValidator : AbstractValidator<SaveNotificationTemplateCommand>
{
    public SaveNotificationTemplateCommandValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Channel).IsInEnum();
        RuleFor(x => x.Body).NotEmpty().WithMessage("Write the message text.");
        RuleFor(x => x.Body).MaximumLength(NotificationCatalog.SmsMaxLength).When(x => x.Channel == MessageChannel.Sms)
            .WithMessage("An SMS can have at most 480 characters.");
        RuleFor(x => x.Body).MaximumLength(NotificationCatalog.EmailMaxLength).When(x => x.Channel == MessageChannel.Email)
            .WithMessage("The e-mail text can have at most 4000 characters.");
        RuleFor(x => x.Subject).NotEmpty().When(x => x.Channel == MessageChannel.Email).WithMessage("Write the e-mail subject.");
        RuleFor(x => x.Subject).MaximumLength(200);
    }
}

public sealed class SaveNotificationTemplateCommandHandler : IRequestHandler<SaveNotificationTemplateCommand, NotificationTemplateDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public SaveNotificationTemplateCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<NotificationTemplateDto> Handle(SaveNotificationTemplateCommand r, CancellationToken ct)
    {
        TemplateRules.EnsureManager(_user);
        var hospitalId = TemplateRules.HospitalOf(_user);
        var subject = r.Channel == MessageChannel.Email ? r.Subject?.Trim() : null;
        var body = r.Body.Replace("\r\n", "\n").Trim();
        var unknown = NotificationCatalog.UnknownPlaceholders(r.Kind, subject, body);
        if (unknown.Count > 0)
            throw new InvalidOperationException(Tr.F("Unknown placeholders: {0}.", string.Join(", ", unknown.Select(u => "{{" + u + "}}"))));

        var t = await _db.NotificationTemplates.FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.Kind == r.Kind && x.Channel == r.Channel, ct);
        if (t is null)
        {
            t = new NotificationTemplate { HospitalId = hospitalId, Kind = r.Kind, Channel = r.Channel };
            _db.NotificationTemplates.Add(t);
        }
        t.Subject = subject;
        t.Body = body;
        t.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return new NotificationTemplateDto(t.Kind, t.Channel, t.Subject, t.Body, t.IsActive, true, NotificationCatalog.Placeholders(t.Kind),
            t.Channel == MessageChannel.Sms ? NotificationCatalog.SmsMaxLength : NotificationCatalog.EmailMaxLength);
    }
}

/// <summary>Drops the hospital's own text so the built-in one (and its default on/off) applies again.</summary>
public sealed record ResetNotificationTemplateCommand(NotificationKind Kind, MessageChannel Channel) : IRequest;

public sealed class ResetNotificationTemplateCommandHandler : IRequestHandler<ResetNotificationTemplateCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public ResetNotificationTemplateCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task Handle(ResetNotificationTemplateCommand r, CancellationToken ct)
    {
        TemplateRules.EnsureManager(_user);
        var hospitalId = TemplateRules.HospitalOf(_user);
        var t = await _db.NotificationTemplates.FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.Kind == r.Kind && x.Channel == r.Channel, ct);
        if (t is null) return;
        _db.NotificationTemplates.Remove(t);
        await _db.SaveChangesAsync(ct);
    }
}

public sealed record NotificationPreviewDto(string? Subject, string Body, int Length, int SmsParts);

public sealed record PreviewNotificationTemplateQuery(NotificationKind Kind, MessageChannel Channel, string? Subject, string Body) : IRequest<NotificationPreviewDto>;

public sealed class PreviewNotificationTemplateQueryHandler : IRequestHandler<PreviewNotificationTemplateQuery, NotificationPreviewDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public PreviewNotificationTemplateQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<NotificationPreviewDto> Handle(PreviewNotificationTemplateQuery r, CancellationToken ct)
    {
        TemplateRules.EnsureManager(_user);
        var unknown = NotificationCatalog.UnknownPlaceholders(r.Kind, r.Subject, r.Body);
        if (unknown.Count > 0)
            throw new InvalidOperationException(Tr.F("Unknown placeholders: {0}.", string.Join(", ", unknown.Select(u => "{{" + u + "}}"))));
        var values = new Dictionary<string, string?>(NotificationCatalog.Sample(r.Kind));
        if (_user.HospitalId is int h)
        {
            var hospital = await _db.Hospitals.AsNoTracking().Where(x => x.Id == h).Select(x => new { x.Name, x.Phone }).FirstOrDefaultAsync(ct);
            if (hospital is not null) { values["hospital"] = hospital.Name; values["hospitalPhone"] = hospital.Phone ?? values["hospitalPhone"]; }
        }
        var body = NotificationCatalog.Render(r.Body ?? "", values);
        var subject = r.Channel == MessageChannel.Email && r.Subject is not null ? NotificationCatalog.Render(r.Subject, values) : null;
        // GSM-7 segments: 160 characters alone, 153 each when split.
        var parts = r.Channel == MessageChannel.Sms ? (body.Length <= 160 ? 1 : (int)Math.Ceiling(body.Length / 153.0)) : 0;
        return new NotificationPreviewDto(subject, body, body.Length, parts);
    }
}
