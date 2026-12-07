using HrmsH.Api.Models;
using HrmsH.Application.Staff.Roster;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Staff roster: shifts, on-call and leaves. Planning and decisions are checked in the handlers (managers only).</summary>
[ApiController]
[Route("api/staff-roster")]
[Authorize(Roles = HrmsH.Domain.Identity.SystemRoles.AnyStaff)]
public sealed class StaffRosterController : ControllerBase
{
    private readonly IMediator _mediator;
    public StaffRosterController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<RosterDto>>> Get([FromQuery] DateOnly from, [FromQuery] int days = 7,
        [FromQuery] int? departmentId = null, [FromQuery] StaffType? staffType = null, CancellationToken ct = default) =>
        Ok(ApiResponse<RosterDto>.Ok(await _mediator.Send(new GetRosterQuery(from, days, departmentId, staffType), ct)));

    [HttpPost("shifts")]
    public async Task<ActionResult<ApiResponse<int>>> SaveShift([FromBody] SaveStaffShiftCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body, ct)));

    [HttpDelete("shifts/{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteShift(int id, CancellationToken ct)
    {
        await _mediator.Send(new DeleteStaffShiftCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpPost("copy-week")]
    public async Task<ActionResult<ApiResponse<CopyRosterResultDto>>> CopyWeek([FromBody] CopyRosterWeekCommand body, CancellationToken ct) =>
        Ok(ApiResponse<CopyRosterResultDto>.Ok(await _mediator.Send(body, ct)));

    [HttpGet("leaves")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StaffLeaveDto>>>> Leaves([FromQuery] StaffLeaveStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<StaffLeaveDto>>.Ok(await _mediator.Send(new GetStaffLeavesQuery(status), ct)));

    [HttpPost("leaves")]
    public async Task<ActionResult<ApiResponse<StaffLeaveDto>>> RequestLeave([FromBody] RequestStaffLeaveCommand body, CancellationToken ct) =>
        Ok(ApiResponse<StaffLeaveDto>.Ok(await _mediator.Send(body, ct)));

    public sealed record DecisionRequest(bool Approve, string? Note, bool RemoveShifts = false);

    [HttpPost("leaves/{id:int}/decide")]
    public async Task<ActionResult<ApiResponse<StaffLeaveDto>>> Decide(int id, [FromBody] DecisionRequest body, CancellationToken ct) =>
        Ok(ApiResponse<StaffLeaveDto>.Ok(await _mediator.Send(new DecideStaffLeaveCommand(id, body.Approve, body.Note, body.RemoveShifts), ct)));

    [HttpPost("leaves/{id:int}/cancel")]
    public async Task<ActionResult<ApiResponse<object>>> Cancel(int id, CancellationToken ct)
    {
        await _mediator.Send(new CancelStaffLeaveCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
