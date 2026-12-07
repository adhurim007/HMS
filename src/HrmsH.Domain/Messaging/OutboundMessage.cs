using HrmsH.Domain.Common;

namespace HrmsH.Domain.Messaging;

/// <summary>
/// Outbox row for a message to a patient (e.g. an appointment reminder).
/// Written first, delivered later by a background worker, so a failed send can be retried
/// and the same reminder is never sent twice.
/// </summary>
public class OutboundMessage : BaseEntity
{
    public MessageChannel Channel { get; set; } = MessageChannel.Email;
    public string Recipient { get; set; } = default!;
    public string Subject { get; set; } = default!;
    public string Body { get; set; } = default!;

    /// <summary>What triggered the message, e.g. "AppointmentReminder".</summary>
    public string Kind { get; set; } = default!;
    public int? RelatedId { get; set; }
    public int? PatientId { get; set; }

    public OutboundMessageStatus Status { get; set; } = OutboundMessageStatus.Pending;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime? SentAt { get; set; }
}

public enum MessageChannel
{
    Email = 0,
    Sms = 1
}

public enum OutboundMessageStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
    Skipped = 3
}

public enum NotificationKind
{
    AppointmentReminder = 0,
    ResultReady = 1,
    InvoiceIssued = 2,
    PortalMessage = 3,
    /// <summary>An appointment was booked or moved.</summary>
    AppointmentBooked = 4,
    AppointmentCancelled = 5
}

/// <summary>
/// A hospital's own text for a patient notification on one channel. Without a row the built-in text is used.
/// Placeholders are written as {{name}}.
/// </summary>
public class NotificationTemplate : BaseEntity
{
    public int HospitalId { get; set; }
    public NotificationKind Kind { get; set; }
    public MessageChannel Channel { get; set; }
    /// <summary>E-mail subject; not used for SMS.</summary>
    public string? Subject { get; set; }
    public string Body { get; set; } = default!;
    public bool IsActive { get; set; } = true;
}
