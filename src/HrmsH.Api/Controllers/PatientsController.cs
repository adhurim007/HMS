using HrmsH.Api.Models;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Patients.Commands;
using HrmsH.Application.Patients.Dtos;
using HrmsH.Application.Patients.Queries;
using HrmsH.Application.Patients.Timeline;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Patients (hospital-scoped by the global filter; doctor-only users see their own patients in the list).</summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class PatientsController : ControllerBase
{
    private readonly IMediator _mediator;

    public PatientsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<PatientDto>>> GetList(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDesc = false,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetPatientsQuery(new PaginationParams
        {
            PageNumber = pageNumber, PageSize = pageSize, SortBy = sortBy, SortDesc = sortDesc, Search = search
        }), ct);
        return Ok(new PagedApiResponse<PatientDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("by-mrn/{mrn}")]
    public async Task<ActionResult<ApiResponse<PatientDto>>> GetByMedicalRecordNumber([FromRoute] string mrn, CancellationToken ct) =>
        Ok(ApiResponse<PatientDto>.Ok(await _mediator.Send(new GetPatientByMrnQuery(mrn), ct)));

    /// <summary>Chronological history of the patient (visits, appointments, lab, prescriptions, billing).</summary>
    [HttpGet("{id:int}/timeline")]
    public async Task<ActionResult<ApiResponse<PatientTimelineDto>>> Timeline([FromRoute] int id, CancellationToken ct) =>
        Ok(ApiResponse<PatientTimelineDto>.Ok(await _mediator.Send(new GetPatientTimelineQuery(id), ct)));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<PatientDto>>> GetById([FromRoute] int id, CancellationToken ct) =>
        Ok(ApiResponse<PatientDto>.Ok(await _mediator.Send(new GetPatientByIdQuery(id), ct)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<PatientDto>>> Create([FromBody] CreatePatientCommand command, CancellationToken ct)
    {
        var dto = await _mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, ApiResponse<PatientDto>.Ok(dto));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResponse<PatientDto>>> Update([FromRoute] int id, [FromBody] UpdatePatientCommand command, CancellationToken ct)
    {
        if (id != command.Id)
            return BadRequest(ApiResponse<PatientDto>.Fail("Route id does not match body id."));
        return Ok(ApiResponse<PatientDto>.Ok(await _mediator.Send(command, ct)));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.HospitalAdmin + "," + SystemRoles.Manager)]
    public async Task<ActionResult<ApiResponse<object>>> Delete([FromRoute] int id, CancellationToken ct)
    {
        await _mediator.Send(new DeletePatientCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
