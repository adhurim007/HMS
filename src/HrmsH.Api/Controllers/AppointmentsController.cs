using HrmsH.Api.Models;
using HrmsH.Application.Appointments;
using HrmsH.Application.Appointments.Calendar;
using HrmsH.Application.Appointments.Commands;
using HrmsH.Application.Appointments.Dtos;
using HrmsH.Application.Appointments.Queries;
using HrmsH.Application.Common.Models;
using HrmsH.Domain.Appointments;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Appointments. "A doctor sees and changes only their own appointments" is enforced in the handlers
/// (ICurrentClinician), so it also holds for every other caller of these commands.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Doctor,Manager,Nurse")] // nurses read only
public sealed class AppointmentsController : ControllerBase
{
    private const string Booking = "SuperAdmin,HospitalAdmin,Reception,Doctor,Manager";

    private readonly IMediator _mediator;

    public AppointmentsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<AppointmentDto>>> Get(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = "date",
        [FromQuery] bool sortDesc = false,
        [FromQuery] string? search = null,
        [FromQuery] int? facilityId = null,
        [FromQuery] int? patientId = null,
        [FromQuery] int? doctorId = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] AppointmentStatus? status = null,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetAppointmentsQuery(
            new PaginationParams { PageNumber = pageNumber, PageSize = pageSize, SortBy = sortBy, SortDesc = sortDesc, Search = search },
            facilityId, patientId, doctorId, departmentId, from, to, status), ct);
        return Ok(new PagedApiResponse<AppointmentDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<AppointmentDto>>> GetById(int id, CancellationToken ct) =>
        Ok(ApiResponse<AppointmentDto>.Ok(await _mediator.Send(new GetAppointmentByIdQuery(id), ct)));

    [HttpPost]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<AppointmentDto>>> Create([FromBody] CreateAppointmentCommand command, CancellationToken ct)
    {
        var dto = await _mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, ApiResponse<AppointmentDto>.Ok(dto));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<AppointmentDto>>> Update(int id, [FromBody] UpdateAppointmentCommand command, CancellationToken ct)
    {
        if (id != command.Id)
            return BadRequest(ApiResponse<AppointmentDto>.Fail("Route id does not match body id."));
        return Ok(ApiResponse<AppointmentDto>.Ok(await _mediator.Send(command, ct)));
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<object>>> ChangeStatus(int id, [FromQuery] AppointmentStatus status, [FromQuery] string? reason, CancellationToken ct)
    {
        await _mediator.Send(new ChangeAppointmentStatusCommand(id, status, reason), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Day / week grid: doctors with working hours and their appointments (at most 14 days).</summary>
    [HttpGet("calendar")]
    public async Task<ActionResult<ApiResponse<AppointmentCalendarDto>>> Calendar(
        [FromQuery] DateTime from, [FromQuery] DateTime to, [FromQuery] int[]? doctorIds, [FromQuery] int? facilityId, [FromQuery] int? departmentId,
        CancellationToken ct) =>
        Ok(ApiResponse<AppointmentCalendarDto>.Ok(await _mediator.Send(new GetAppointmentCalendarQuery(from, to, doctorIds, facilityId, departmentId), ct)));

    public sealed record RescheduleRequest(DateTime NewStart, int? NewDoctorId);

    /// <summary>Drag and drop: move to a new start (and optionally another doctor), keeping the booking rules.</summary>
    [HttpPut("{id:int}/reschedule")]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<AppointmentDto>>> Reschedule(int id, [FromBody] RescheduleRequest r, CancellationToken ct) =>
        Ok(ApiResponse<AppointmentDto>.Ok(await _mediator.Send(new RescheduleAppointmentCommand(id, r.NewStart, r.NewDoctorId), ct)));

    /// <summary>Patients waiting for a free appointment.</summary>
    [HttpGet("waitlist")]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WaitlistEntryDto>>>> Waitlist([FromQuery] int? doctorId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<WaitlistEntryDto>>.Ok(await _mediator.Send(new GetWaitlistQuery(doctorId, date), ct)));

    [HttpPost("waitlist")]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<WaitlistEntryDto>>> AddToWaitlist([FromBody] AddToWaitlistCommand command, CancellationToken ct) =>
        Ok(ApiResponse<WaitlistEntryDto>.Ok(await _mediator.Send(command, ct)));

    [HttpPost("waitlist/{id:int}/remove")]
    [Authorize(Roles = Booking)]
    public async Task<ActionResult<ApiResponse<object>>> RemoveFromWaitlist(int id, CancellationToken ct)
    {
        await _mediator.Send(new RemoveFromWaitlistCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
