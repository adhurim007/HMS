using HrmsH.Api.Models;
using HrmsH.Application.Assets;
using HrmsH.Domain.Assets;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Rooms and equipment register with maintenance. Changes are checked in the handlers (managers; any staff may report a fault).</summary>
[ApiController]
[Route("api/assets")]
[Authorize(Roles = HrmsH.Domain.Identity.SystemRoles.AnyStaff)]
public sealed class AssetsController : ControllerBase
{
    private readonly IMediator _mediator;
    public AssetsController(IMediator mediator) => _mediator = mediator;

    [HttpGet("summary")]
    public async Task<ActionResult<ApiResponse<AssetsSummaryDto>>> Summary([FromQuery] int dueSoonDays = 30, CancellationToken ct = default) =>
        Ok(ApiResponse<AssetsSummaryDto>.Ok(await _mediator.Send(new GetAssetsSummaryQuery(dueSoonDays), ct)));

    [HttpGet("rooms")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RoomDto>>>> Rooms([FromQuery] int? facilityId, [FromQuery] bool includeInactive = false,
        CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<RoomDto>>.Ok(await _mediator.Send(new GetRoomsQuery(facilityId, includeInactive), ct)));

    [HttpPost("rooms")]
    public async Task<ActionResult<ApiResponse<int>>> SaveRoom([FromBody] SaveRoomCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body, ct)));

    public sealed record StatusRequest<T>(T Status, string? Note);

    [HttpPost("rooms/{id:int}/status")]
    public async Task<ActionResult<ApiResponse<object>>> RoomStatus(int id, [FromBody] StatusRequest<RoomStatus> body, CancellationToken ct)
    {
        await _mediator.Send(new SetRoomStatusCommand(id, body.Status, body.Note), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("equipment")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<EquipmentDto>>>> Equipment([FromQuery] int? facilityId, [FromQuery] int? roomId,
        [FromQuery] EquipmentStatus? status, [FromQuery] string? search, [FromQuery] int? dueWithinDays, [FromQuery] bool includeRetired = false,
        CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<EquipmentDto>>.Ok(await _mediator.Send(
            new GetEquipmentQuery(facilityId, roomId, status, search, dueWithinDays, includeRetired), ct)));

    [HttpPost("equipment")]
    public async Task<ActionResult<ApiResponse<int>>> SaveEquipment([FromBody] SaveEquipmentCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body, ct)));

    [HttpPost("equipment/{id:int}/status")]
    public async Task<ActionResult<ApiResponse<object>>> EquipmentStatus(int id, [FromBody] StatusRequest<EquipmentStatus> body, CancellationToken ct)
    {
        await _mediator.Send(new SetEquipmentStatusCommand(id, body.Status, body.Note), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("equipment/{id:int}/maintenance")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MaintenanceRecordDto>>>> History(int id, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<MaintenanceRecordDto>>.Ok(await _mediator.Send(new GetMaintenanceHistoryQuery(id), ct)));

    [HttpPost("equipment/{id:int}/maintenance")]
    public async Task<ActionResult<ApiResponse<MaintenanceRecordDto>>> RecordMaintenance(int id, [FromBody] RecordMaintenanceCommand body,
        CancellationToken ct) =>
        Ok(ApiResponse<MaintenanceRecordDto>.Ok(await _mediator.Send(body with { EquipmentId = id }, ct)));
}
