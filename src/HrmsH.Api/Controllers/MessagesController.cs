using HrmsH.Api.Models;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Api.Controllers;

/// <summary>Outbox of patient messages (appointment reminders): monitoring and a manual run.</summary>
[ApiController]
[Route("api/messages")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
public sealed class MessagesController : ControllerBase
{
    private readonly IHrmsDbContext _db;

    public MessagesController(IHrmsDbContext db) => _db = db;

    public sealed record MessageDto(int Id, MessageChannel Channel, string Recipient, string Subject, string Kind,
        int? RelatedId, OutboundMessageStatus Status, int Attempts, string? LastError, DateTime CreatedAt, DateTime? SentAt);

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<MessageDto>>> List(
        [FromQuery] OutboundMessageStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        // Messages are tied to patients; only show those of patients visible to this user.
        var q = _db.OutboundMessages.AsNoTracking()
            .Where(m => m.PatientId == null || _db.Patients.Any(p => p.Id == m.PatientId));
        if (status.HasValue)
            q = q.Where(m => m.Status == status.Value);

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(m => m.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new MessageDto(m.Id, m.Channel, m.Recipient, m.Subject, m.Kind, m.RelatedId,
                m.Status, m.Attempts, m.LastError, m.CreatedAt, m.SentAt))
            .ToListAsync();

        return Ok(new PagedApiResponse<MessageDto> { Success = true, Items = items, TotalCount = total });
    }

    /// <summary>Runs the reminder job now (queue tomorrow's reminders and deliver pending ones).</summary>
    [HttpPost("run-reminders")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<ReminderRunResult>>> RunReminders(
        [FromServices] AppointmentReminderProcessor processor, CancellationToken ct)
        => Ok(ApiResponse<ReminderRunResult>.Ok(await processor.RunAsync(ct)));
}
