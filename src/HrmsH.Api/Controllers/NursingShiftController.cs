using HrmsH.Api.Models;
using HrmsH.Application.Inpatient;
using HrmsH.Domain.Inpatient;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Nursing shift board, tasks for admitted patients and the SBAR shift handover.</summary>
[ApiController]
[Route("api/nursing")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse")]
public sealed class NursingShiftController : ControllerBase
{
    private const string Writers = "SuperAdmin,HospitalAdmin,Manager,Nurse,Doctor";
    private readonly IMediator _mediator;

    public NursingShiftController(IMediator mediator) => _mediator = mediator;

    [HttpGet("board")]
    public async Task<ActionResult<ApiResponse<ShiftBoardDto>>> Board(
        [FromQuery] int? wardId, [FromQuery] DateOnly? date, [FromQuery] ShiftKind? shift, CancellationToken ct) =>
        Ok(ApiResponse<ShiftBoardDto>.Ok(await _mediator.Send(new GetShiftBoardQuery(wardId, date, shift), ct)));

    [HttpGet("admissions/{admissionId:int}/tasks")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NursingTaskDto>>>> Tasks(int admissionId, [FromQuery] bool openOnly = false, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<NursingTaskDto>>.Ok(await _mediator.Send(new GetNursingTasksQuery(admissionId, openOnly), ct)));

    [HttpPost("admissions/{admissionId:int}/tasks")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<NursingTaskDto>>> CreateTask(int admissionId, [FromBody] CreateNursingTaskCommand body, CancellationToken ct) =>
        Ok(ApiResponse<NursingTaskDto>.Ok(await _mediator.Send(body with { AdmissionId = admissionId }, ct)));

    public sealed record CompleteRequest(NursingTaskStatus Status, string? Note);

    [HttpPost("tasks/{taskId:int}/complete")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<NursingTaskDto>>> Complete(int taskId, [FromBody] CompleteRequest body, CancellationToken ct) =>
        Ok(ApiResponse<NursingTaskDto>.Ok(await _mediator.Send(new CompleteNursingTaskCommand(taskId, body.Status, body.Note), ct)));

    [HttpPost("tasks/{taskId:int}/cancel")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<object>>> Cancel(int taskId, CancellationToken ct)
    {
        await _mediator.Send(new CancelNursingTaskCommand(taskId), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("admissions/{admissionId:int}/handovers")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NursingHandoverDto>>>> Handovers(int admissionId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<NursingHandoverDto>>.Ok(await _mediator.Send(new GetHandoversQuery(admissionId), ct)));

    [HttpGet("admissions/{admissionId:int}/handover-draft")]
    public async Task<ActionResult<ApiResponse<HandoverDraftDto>>> Draft(int admissionId, CancellationToken ct) =>
        Ok(ApiResponse<HandoverDraftDto>.Ok(await _mediator.Send(new GetHandoverDraftQuery(admissionId), ct)));

    [HttpPost("admissions/{admissionId:int}/handovers")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<NursingHandoverDto>>> SaveHandover(int admissionId, [FromBody] SaveHandoverCommand body, CancellationToken ct) =>
        Ok(ApiResponse<NursingHandoverDto>.Ok(await _mediator.Send(body with { AdmissionId = admissionId }, ct)));

    [HttpPost("handovers/{id:int}/acknowledge")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<NursingHandoverDto>>> Acknowledge(int id, CancellationToken ct) =>
        Ok(ApiResponse<NursingHandoverDto>.Ok(await _mediator.Send(new AcknowledgeHandoverCommand(id), ct)));
}
