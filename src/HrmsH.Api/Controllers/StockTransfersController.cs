using HrmsH.Api.Models;
using HrmsH.Application.Pharmacy.Stock.Transfers;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Transfers between facilities: request → shipment → receipt.</summary>
[ApiController]
[Route("api/stock-transfers")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Pharmacist,Manager,Finance")]
public sealed class StockTransfersController : ControllerBase
{
    private const string Writers = "SuperAdmin,HospitalAdmin,Pharmacist,Manager";
    private readonly IMediator _mediator;
    public StockTransfersController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StockTransferDto>>>> List([FromQuery] bool open = true, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<StockTransferDto>>.Ok(await _mediator.Send(new GetStockTransfersQuery(open), ct)));

    [HttpPost]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<StockTransferDto>>> Request([FromBody] RequestStockTransferCommand body, CancellationToken ct) =>
        Ok(ApiResponse<StockTransferDto>.Ok(await _mediator.Send(body, ct)));

    public sealed record ShipRequest(IReadOnlyList<ShipLineInput>? Quantities);

    [HttpPost("{id:int}/ship")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<StockTransferDto>>> Ship(int id, [FromBody] ShipRequest body, CancellationToken ct) =>
        Ok(ApiResponse<StockTransferDto>.Ok(await _mediator.Send(new ShipStockTransferCommand(id, body.Quantities), ct)));

    public sealed record NoteRequest(string? Note);

    [HttpPost("{id:int}/receive")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<StockTransferDto>>> Receive(int id, [FromBody] NoteRequest body, CancellationToken ct) =>
        Ok(ApiResponse<StockTransferDto>.Ok(await _mediator.Send(new ReceiveStockTransferCommand(id, body.Note), ct)));

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = Writers)]
    public async Task<ActionResult<ApiResponse<StockTransferDto>>> Cancel(int id, [FromBody] NoteRequest body, CancellationToken ct) =>
        Ok(ApiResponse<StockTransferDto>.Ok(await _mediator.Send(new CancelStockTransferCommand(id, body.Note ?? ""), ct)));
}
