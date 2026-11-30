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
