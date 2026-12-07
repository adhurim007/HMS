using HrmsH.Api.Models;
using HrmsH.Application.Messaging;
using HrmsH.Domain.Messaging;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Texts of patient notifications (appointment reminder, results ready, invoice) per channel. Managers only (checked in the handlers).</summary>
[ApiController]
[Route("api/notification-templates")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
public sealed class NotificationTemplatesController : ControllerBase
{
    private readonly IMediator _mediator;
    public NotificationTemplatesController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NotificationTemplateDto>>>> List(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<NotificationTemplateDto>>.Ok(await _mediator.Send(new GetNotificationTemplatesQuery(), ct)));

    [HttpPut]
    public async Task<ActionResult<ApiResponse<NotificationTemplateDto>>> Save([FromBody] SaveNotificationTemplateCommand body, CancellationToken ct) =>
        Ok(ApiResponse<NotificationTemplateDto>.Ok(await _mediator.Send(body, ct)));

    [HttpDelete("{kind}/{channel}")]
    public async Task<ActionResult<ApiResponse<object>>> Reset(NotificationKind kind, MessageChannel channel, CancellationToken ct)
    {
        await _mediator.Send(new ResetNotificationTemplateCommand(kind, channel), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Renders a text with sample values; a read, so it needs only the view permission.</summary>
    [HttpPost("preview")]
    [HrmsH.Api.Authorization.Permission("view")]
    public async Task<ActionResult<ApiResponse<NotificationPreviewDto>>> Preview([FromBody] PreviewNotificationTemplateQuery body, CancellationToken ct) =>
        Ok(ApiResponse<NotificationPreviewDto>.Ok(await _mediator.Send(body, ct)));
}
