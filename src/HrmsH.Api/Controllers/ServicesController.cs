using HrmsH.Api.Models;
using HrmsH.Application.Billing.Dtos;
using HrmsH.Application.Billing.Services.Commands;
using HrmsH.Application.Billing.Services;
using HrmsH.Application.Billing.Services.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Finance,Manager,Doctor")]
public sealed class ServicesController : ControllerBase
{
    private readonly IMediator _mediator;

    public ServicesController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<ServiceItemListDto>>> GetList(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDescending = false,
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null)
    {
        var result = await _mediator.Send(new GetServiceItemsQuery(search, isActive, page, pageSize, sortBy, sortDescending));
        return Ok(new PagedApiResponse<ServiceItemListDto>
        {
            Success = true,
            Items = result.Items,
            TotalCount = result.TotalCount
        });
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<ServiceItemDto>>> GetById([FromRoute] int id)
    {
        var dto = await _mediator.Send(new GetServiceItemByIdQuery(id));
        if (dto is null)
            return NotFound(ApiResponse<ServiceItemDto>.Fail("Service item not found."));
        return Ok(ApiResponse<ServiceItemDto>.Ok(dto));
    }

    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Finance")] // prices: not reception or doctors
    [HttpPost]
    public async Task<ActionResult<ApiResponse<ServiceItemDto>>> Create([FromBody] CreateServiceItemCommand command)
    {
        var dto = await _mediator.Send(command);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, ApiResponse<ServiceItemDto>.Ok(dto));
    }

    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Finance")] // prices: not reception or doctors
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResponse<ServiceItemDto>>> Update([FromRoute] int id, [FromBody] UpdateServiceItemCommand command)
    {
        if (id != command.Id)
            return BadRequest(ApiResponse<ServiceItemDto>.Fail("Route id does not match body id."));
        var dto = await _mediator.Send(command);
        return Ok(ApiResponse<ServiceItemDto>.Ok(dto));
    }

    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Finance")] // prices: not reception or doctors
    [HttpDelete("{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> Delete([FromRoute] int id)
    {
        await _mediator.Send(new DeleteServiceItemCommand(id));
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    public sealed class UpdateServiceAssignmentsRequest
    {
        public IReadOnlyList<int>? ServiceItemIds { get; set; }
    }

    [HttpGet("department/{departmentId:int}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<int>>>> GetForDepartment(int departmentId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<int>>.Ok(await _mediator.Send(new GetDepartmentServicesQuery(departmentId), ct)));

    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
    [HttpPut("department/{departmentId:int}")]
    public async Task<ActionResult<ApiResponse<object>>> UpdateForDepartment(int departmentId, [FromBody] UpdateServiceAssignmentsRequest request, CancellationToken ct)
    {
        await _mediator.Send(new SetDepartmentServicesCommand(departmentId, request.ServiceItemIds), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("doctor/{staffMemberId:int}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<int>>>> GetForDoctor(int staffMemberId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<int>>.Ok(await _mediator.Send(new GetDoctorServicesQuery(staffMemberId), ct)));

    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
    [HttpPut("doctor/{staffMemberId:int}")]
    public async Task<ActionResult<ApiResponse<object>>> UpdateForDoctor(int staffMemberId, [FromBody] UpdateServiceAssignmentsRequest request, CancellationToken ct)
    {
        await _mediator.Send(new SetDoctorServicesCommand(staffMemberId, request.ServiceItemIds), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Services the signed-in doctor may record (own list + department list).</summary>
    [HttpGet("for-me")]
    [Authorize(Roles = "Doctor")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ServiceItemListDto>>>> GetForMe(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ServiceItemListDto>>.Ok(await _mediator.Send(new GetMyServicesQuery(), ct)));
}
