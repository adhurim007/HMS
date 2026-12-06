using HrmsH.Api.Models;
using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Domain.Diagnostics;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Critical laboratory values and their confirmation. Deliberately outside the permissions matrix:
/// closing the laboratory module for a role must never hide a critical value from the doctor who ordered the test.
/// </summary>
[ApiController]
[Route("api/lab-critical-alerts")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Laboratory,Laboratori,laboratory,laboratori")]
public sealed class LabCriticalAlertsController : ControllerBase
{
    private readonly IMediator _mediator;

    public LabCriticalAlertsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LabCriticalAlertDto>>>> List(
        [FromQuery] bool openOnly = true, [FromQuery] int days = 7, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<LabCriticalAlertDto>>.Ok(await _mediator.Send(new GetLabCriticalAlertsQuery(openOnly, days), ct)));

    /// <summary>For the banner on every page (polled).</summary>
    [HttpGet("mine")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LabCriticalAlertDto>>>> Mine(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LabCriticalAlertDto>>.Ok(await _mediator.Send(new GetMyLabCriticalAlertsQuery(), ct)));

    public sealed record AcknowledgeRequest(CriticalAlertChannel Channel, string? CommunicatedTo, string? Note);

    [HttpPost("{id:int}/acknowledge")]
    public async Task<ActionResult<ApiResponse<LabCriticalAlertDto>>> Acknowledge(int id, [FromBody] AcknowledgeRequest r, CancellationToken ct) =>
        Ok(ApiResponse<LabCriticalAlertDto>.Ok(await _mediator.Send(new AcknowledgeLabCriticalAlertCommand(id, r.Channel, r.CommunicatedTo, r.Note), ct)));
}
