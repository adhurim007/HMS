using HrmsH.Api.Models;
using HrmsH.Application.Dashboard;
using HrmsH.Application.Search;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class DashboardController : ControllerBase
{
    private readonly IMediator _mediator;

    public DashboardController(IMediator mediator) => _mediator = mediator;

    /// <summary>Role-aware KPIs for the home dashboard in a single request.</summary>
    [HttpGet("dashboard/summary")]
    public async Task<ActionResult<ApiResponse<DashboardSummaryDto>>> Summary()
    {
        var dto = await _mediator.Send(new GetDashboardSummaryQuery());
        return Ok(ApiResponse<DashboardSummaryDto>.Ok(dto));
    }

    /// <summary>Global quick search (patients, invoices) for the Ctrl+K palette.</summary>
    [HttpGet("search")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<GlobalSearchResultDto>>>> Search([FromQuery] string q)
    {
        var results = await _mediator.Send(new GlobalSearchQuery(q));
        return Ok(ApiResponse<IReadOnlyList<GlobalSearchResultDto>>.Ok(results));
    }
}
