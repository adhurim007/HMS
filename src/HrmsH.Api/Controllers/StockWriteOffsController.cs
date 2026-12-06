using HrmsH.Api.Models;
using HrmsH.Application.Pharmacy.Stock.WriteOffs;
using HrmsH.Domain.Pharmacy;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Returns to suppliers and write-offs of expired or damaged stock.</summary>
[ApiController]
[Route("api/stock-write-offs")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Pharmacist,Manager,Finance")]
public sealed class StockWriteOffsController : ControllerBase
{
    private readonly IMediator _mediator;
    public StockWriteOffsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<StockWriteOffListDto>>> List(
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] StockWriteOffKind? kind, CancellationToken ct) =>
        Ok(ApiResponse<StockWriteOffListDto>.Ok(await _mediator.Send(new GetStockWriteOffsQuery(from, to, kind), ct)));

    [HttpGet("expiring")]
    public async Task<ActionResult<ApiResponse<ExpiringStockDto>>> Expiring([FromQuery] int days = 90, CancellationToken ct = default) =>
        Ok(ApiResponse<ExpiringStockDto>.Ok(await _mediator.Send(new GetExpiringStockQuery(days), ct)));

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Pharmacist,Manager")]
    public async Task<ActionResult<ApiResponse<StockWriteOffDto>>> Create([FromBody] CreateStockWriteOffCommand body, CancellationToken ct) =>
        Ok(ApiResponse<StockWriteOffDto>.Ok(await _mediator.Send(body, ct)));
}
