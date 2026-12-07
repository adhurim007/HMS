using HrmsH.Api.Models;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Cashier shifts: open with a float, take payments, close with a cash count.</summary>
[ApiController]
[Route("api/cash-register")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Finance,Manager,Pharmacist,Laboratory")]
public sealed class CashRegisterController : ControllerBase
{
    private readonly IMediator _mediator;

    public CashRegisterController(IMediator mediator) => _mediator = mediator;

    public sealed record OpenRequest(decimal OpeningBalance, string? Notes);
    public sealed record CloseRequest(decimal CountedCash, string? Notes);

    [HttpGet("current")]
    public async Task<ActionResult<ApiResponse<CashRegisterSessionDto?>>> Current()
    {
        var dto = await _mediator.Send(new GetCurrentCashRegisterSessionQuery());
        return Ok(ApiResponse<CashRegisterSessionDto?>.Ok(dto));
    }

    [HttpGet("sessions")]
    public async Task<ActionResult<PagedApiResponse<CashRegisterSessionDto>>> Sessions(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] CashRegisterSessionStatus? status,
        [FromQuery] bool onlyMine = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _mediator.Send(new GetCashRegisterSessionsQuery(from, to, status, onlyMine, page, pageSize));
        return Ok(new PagedApiResponse<CashRegisterSessionDto>
        {
            Success = true,
            Items = result.Items,
            TotalCount = result.TotalCount
        });
    }

    [HttpGet("sessions/{id:int}")]
    public async Task<ActionResult<ApiResponse<CashRegisterSessionDto>>> Get([FromRoute] int id)
    {
        var dto = await _mediator.Send(new GetCashRegisterSessionByIdQuery(id));
        return Ok(ApiResponse<CashRegisterSessionDto>.Ok(dto));
    }

    /// <summary>End-of-shift Z report (PDF): totals per method, cash count and every payment of the shift.</summary>
    [HttpGet("sessions/{id:int}/z-report")]
    public async Task<IActionResult> ZReport([FromRoute] int id, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new HrmsH.Application.Reports.Center.GetCashRegisterZReportQuery(id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpPost("open")]
    public async Task<ActionResult<ApiResponse<CashRegisterSessionDto>>> Open([FromBody] OpenRequest request)
    {
        var dto = await _mediator.Send(new OpenCashRegisterSessionCommand(request.OpeningBalance, request.Notes));
        return Ok(ApiResponse<CashRegisterSessionDto>.Ok(dto));
    }

    [HttpPost("sessions/{id:int}/close")]
    public async Task<ActionResult<ApiResponse<CashRegisterSessionDto>>> Close([FromRoute] int id, [FromBody] CloseRequest request)
    {
        var dto = await _mediator.Send(new CloseCashRegisterSessionCommand(id, request.CountedCash, request.Notes));
        return Ok(ApiResponse<CashRegisterSessionDto>.Ok(dto));
    }
}
