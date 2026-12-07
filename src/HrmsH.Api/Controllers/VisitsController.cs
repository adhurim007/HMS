using HrmsH.Api.Models;
using HrmsH.Application.Patients.Visits.Commands;
using HrmsH.Application.Patients.Visits.Dtos;
using HrmsH.Application.Patients.Visits.Queries;
using HrmsH.Application.Patients.Visits;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Visits. The doctor-ownership rule lives in the handlers (ICurrentClinician).</summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Doctor,Nurse,Manager,Laboratory")]
public sealed class VisitsController : ControllerBase
{
    /// <summary>Who writes the medical record. Nurses add vital signs; reception and the laboratory only read.</summary>
    private const string ClinicalRoles = "SuperAdmin,Doctor";

    private readonly IMediator _mediator;

    public VisitsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<VisitListDto>>> GetList(
        [FromQuery] int? facilityId = null,
        [FromQuery] int? patientId = null,
        [FromQuery] int? doctorId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDescending = true,
        [FromQuery] string? search = null,
        [FromQuery] VisitStatus? status = null,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetVisitsQuery(facilityId, patientId, doctorId, from, to,
            Math.Max(1, page), Math.Clamp(pageSize, 1, 500), sortBy, sortDescending, search, status), ct);
        return Ok(new PagedApiResponse<VisitListDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<VisitDto>>> GetById([FromRoute] int id, CancellationToken ct)
    {
        var dto = await _mediator.Send(new GetVisitByIdQuery(id), ct);
        return dto is null
            ? NotFound(ApiResponse<VisitDto>.Fail("Visit not found."))
            : Ok(ApiResponse<VisitDto>.Ok(dto));
    }

    [HttpPost]
    [Authorize(Roles = ClinicalRoles)]
    public async Task<ActionResult<ApiResponse<VisitDto>>> Create([FromBody] CreateVisitCommand command, CancellationToken ct)
    {
        var dto = await _mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, ApiResponse<VisitDto>.Ok(dto));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = ClinicalRoles)]
    public async Task<ActionResult<ApiResponse<VisitDto>>> Update([FromRoute] int id, [FromBody] UpdateVisitCommand command, CancellationToken ct)
    {
        if (id != command.Id)
            return BadRequest(ApiResponse<VisitDto>.Fail("Route id does not match body id."));
        return Ok(ApiResponse<VisitDto>.Ok(await _mediator.Send(command, ct)));
    }

    /// <summary>Soft-deletes a visit (refused when it has billed services, a dispensed prescription or lab orders).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor")]
    public async Task<ActionResult<ApiResponse<object>>> Delete([FromRoute] int id, CancellationToken ct)
    {
        await _mediator.Send(new DeleteVisitCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>The signed-in doctor's patients today.</summary>
    [HttpGet("my-day")]
    [Authorize(Roles = ClinicalRoles)]
    public async Task<ActionResult<ApiResponse<MyDayDto>>> MyDay(CancellationToken ct) =>
        Ok(ApiResponse<MyDayDto>.Ok(await _mediator.Send(new GetMyDayQuery(), ct)));

    /// <summary>Opens the visit of an appointment, a waiting-room ticket or a walk-in patient (idempotent).</summary>
    [HttpPost("start")]
    [Authorize(Roles = ClinicalRoles)]
    public async Task<ActionResult<ApiResponse<VisitDto>>> Start([FromBody] StartVisitCommand command, CancellationToken ct) =>
        Ok(ApiResponse<VisitDto>.Ok(await _mediator.Send(command, ct)));

    [HttpPost("{id:int}/complete")]
    [Authorize(Roles = ClinicalRoles)]
    public async Task<ActionResult<ApiResponse<VisitDto>>> Complete(int id, CancellationToken ct) =>
        Ok(ApiResponse<VisitDto>.Ok(await _mediator.Send(new CompleteVisitCommand(id), ct)));

    [HttpPost("{id:int}/reopen")]
    [Authorize(Roles = ClinicalRoles)]
    public async Task<ActionResult<ApiResponse<VisitDto>>> Reopen(int id, CancellationToken ct) =>
        Ok(ApiResponse<VisitDto>.Ok(await _mediator.Send(new ReopenVisitCommand(id), ct)));
}
