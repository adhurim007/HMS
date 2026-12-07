using HrmsH.Api.Models;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Staff.Doctors;
using HrmsH.Application.Staff.Doctors.Commands;
using HrmsH.Application.Staff.Doctors.Dtos;
using HrmsH.Application.Staff.Doctors.Queries;
using HrmsH.Application.Staff.Dtos;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Doctors: profile, visit settings, weekly schedule and bookable slots. Requests about one doctor implement
/// IDoctorOwnedRequest, so a doctor-only user can read and change only their own (DoctorOwnershipBehavior).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Reception,Nurse,Laboratory,Finance")] // the last three pick a doctor from the list
public sealed class DoctorsController : ControllerBase
{
    private const string Schedulers = "SuperAdmin,HospitalAdmin,Manager,Doctor,Reception";

    private readonly IMediator _mediator;

    public DoctorsController(IMediator mediator) => _mediator = mediator;

    /// <summary>Current logged-in doctor's profile (for appointment form: self + department).</summary>
    [HttpGet("me")]
    [Authorize(Roles = "Doctor")]
    public async Task<ActionResult<ApiResponse<DoctorMeDto>>> GetMe(CancellationToken ct) =>
        Ok(ApiResponse<DoctorMeDto>.Ok(await _mediator.Send(new GetCurrentDoctorQuery(), ct)));

    /// <summary>Creates a doctor with a sign-in account (Doctor role) in one transaction.</summary>
    [HttpPost("with-account")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
    public async Task<ActionResult<ApiResponse<DoctorDto>>> CreateDoctorWithAccount([FromBody] CreateDoctorWithAccountCommand command, CancellationToken ct)
    {
        var dto = await _mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { staffMemberId = dto.StaffMemberId }, ApiResponse<DoctorDto>.Ok(dto));
    }

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<DoctorDto>>> Get(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDesc = false,
        [FromQuery] string? search = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] bool? isActive = null,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetDoctorsQuery(
            new PaginationParams { PageNumber = pageNumber, PageSize = pageSize, SortBy = sortBy, SortDesc = sortDesc, Search = search },
            departmentId, isActive), ct);
        return Ok(new PagedApiResponse<DoctorDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("{staffMemberId:int}")]
    public async Task<ActionResult<ApiResponse<DoctorDto>>> GetById(int staffMemberId, CancellationToken ct) =>
        Ok(ApiResponse<DoctorDto>.Ok(await _mediator.Send(new GetDoctorByIdQuery(staffMemberId), ct)));

    [HttpPost("{staffMemberId:int}/profile")]
    [Authorize(Roles = Schedulers)]
    public async Task<ActionResult<ApiResponse<DoctorDto>>> UpsertProfile(int staffMemberId, [FromBody] UpsertDoctorProfileCommand body, CancellationToken ct)
    {
        if (staffMemberId != body.StaffMemberId)
            return BadRequest(ApiResponse<DoctorDto>.Fail("Route staffMemberId does not match body."));
        return Ok(ApiResponse<DoctorDto>.Ok(await _mediator.Send(body, ct)));
    }

    /// <summary>Get doctor's visit settings (min duration minutes).</summary>
    [HttpGet("{staffMemberId:int}/visit-settings")]
    public async Task<ActionResult<ApiResponse<DoctorVisitSettingsDto?>>> GetVisitSettings(int staffMemberId, CancellationToken ct) =>
        Ok(ApiResponse<DoctorVisitSettingsDto?>.Ok(await _mediator.Send(new GetDoctorVisitSettingsByDoctorIdQuery(staffMemberId), ct)));

    /// <summary>Upsert doctor's visit settings (min duration minutes).</summary>
    [HttpPost("{staffMemberId:int}/visit-settings")]
    [Authorize(Roles = Schedulers)]
    public async Task<ActionResult<ApiResponse<DoctorVisitSettingsDto>>> UpsertVisitSettings(
        int staffMemberId, [FromBody] UpsertDoctorVisitSettingsCommand body, CancellationToken ct)
    {
        if (staffMemberId != body.StaffMemberId)
            return BadRequest(ApiResponse<DoctorVisitSettingsDto>.Fail("Route staffMemberId does not match body.StaffMemberId."));
        return Ok(ApiResponse<DoctorVisitSettingsDto>.Ok(await _mediator.Send(body, ct)));
    }

    /// <summary>Get doctor's weekly schedule (working days + hours).</summary>
    [HttpGet("{staffMemberId:int}/weekly-schedule")]
    public async Task<ActionResult<ApiResponse<DoctorWeeklyScheduleDto>>> GetWeeklySchedule(int staffMemberId, CancellationToken ct) =>
        Ok(ApiResponse<DoctorWeeklyScheduleDto>.Ok(await _mediator.Send(new GetDoctorWeeklyScheduleByDoctorIdQuery(staffMemberId), ct)));

    /// <summary>Upsert doctor's weekly schedule (working days + hours).</summary>
    [HttpPost("{staffMemberId:int}/weekly-schedule")]
    [Authorize(Roles = Schedulers)]
    public async Task<ActionResult<ApiResponse<bool>>> UpsertWeeklySchedule(
        int staffMemberId, [FromBody] UpsertDoctorWeeklyScheduleCommand body, CancellationToken ct)
    {
        if (staffMemberId != body.StaffMemberId)
            return BadRequest(ApiResponse<bool>.Fail("Route staffMemberId does not match body.StaffMemberId."));
        return Ok(ApiResponse<bool>.Ok(await _mediator.Send(body, ct)));
    }

    /// <summary>Available calendar slots for a doctor in a date range (at most 62 days).</summary>
    [HttpGet("{staffMemberId:int}/available-slots")]
    public async Task<ActionResult<ApiResponse<GetDoctorCalendarSlotsDto>>> GetAvailableSlots(
        int staffMemberId, [FromQuery] DateTime from, [FromQuery] DateTime to, CancellationToken ct)
    {
        if (to < from || (to - from).TotalDays > 62)
            return BadRequest(ApiResponse<GetDoctorCalendarSlotsDto>.Fail("Choose a range of at most 62 days, ending after it starts."));
        return Ok(ApiResponse<GetDoctorCalendarSlotsDto>.Ok(
            await _mediator.Send(new GetDoctorCalendarSlotsByDoctorIdQuery(staffMemberId, from.Date, to.Date), ct)));
    }
}
