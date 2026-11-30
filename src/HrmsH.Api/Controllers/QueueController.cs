using HrmsH.Api.Models;
using HrmsH.Application.Queue;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Queue;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Waiting-room queue: check-in, call next, status changes, board and TV display.</summary>
[ApiController]
[Route("api/queue")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class QueueController : ControllerBase
{
    private readonly IMediator _mediator;

    public QueueController(IMediator mediator) => _mediator = mediator;

    public sealed record CheckInRequest(int PatientId, int? DepartmentId, int? DoctorId, int? AppointmentId, QueuePriority Priority, string? Notes);
    public sealed record CallNextRequest(int? DepartmentId, int? DoctorId, string? Room);
    public sealed record ActionRequest(QueueTicketAction Action, string? Room);

    [HttpGet("board")]
    public async Task<ActionResult<ApiResponse<QueueBoardDto>>> Board([FromQuery] int? departmentId, [FromQuery] int? doctorId)
        => Ok(ApiResponse<QueueBoardDto>.Ok(await _mediator.Send(new GetQueueBoardQuery(departmentId, doctorId))));

    [HttpGet("display")]
    public async Task<ActionResult<ApiResponse<QueueDisplayDto>>> Display([FromQuery] int? departmentId)
        => Ok(ApiResponse<QueueDisplayDto>.Ok(await _mediator.Send(new GetQueueDisplayQuery(departmentId))));

    [HttpPost("check-in")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Reception,Nurse,Doctor")]
    public async Task<ActionResult<ApiResponse<QueueTicketDto>>> CheckIn([FromBody] CheckInRequest r)
        => Ok(ApiResponse<QueueTicketDto>.Ok(await _mediator.Send(
            new CheckInPatientCommand(r.PatientId, r.DepartmentId, r.DoctorId, r.AppointmentId, r.Priority, r.Notes))));

    [HttpPost("call-next")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Reception,Nurse,Doctor,Laboratory")]
    public async Task<ActionResult<ApiResponse<QueueTicketDto?>>> CallNext([FromBody] CallNextRequest r)
    {
        var ticket = await _mediator.Send(new CallNextPatientCommand(r.DepartmentId, r.DoctorId, r.Room));
        return Ok(ApiResponse<QueueTicketDto?>.Ok(ticket, ticket is null ? "Nobody is waiting." : null));
    }

    [HttpPost("tickets/{id:int}/action")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Reception,Nurse,Doctor,Laboratory")]
    public async Task<ActionResult<ApiResponse<QueueTicketDto>>> Act([FromRoute] int id, [FromBody] ActionRequest r)
        => Ok(ApiResponse<QueueTicketDto>.Ok(await _mediator.Send(new ChangeQueueTicketCommand(id, r.Action, r.Room))));
}
