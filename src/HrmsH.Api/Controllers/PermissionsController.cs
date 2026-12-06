using HrmsH.Api.Models;
using HrmsH.Application.Administration.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Role × module × action matrix of the current hospital. Not part of the matrix itself, so it cannot be locked away:
/// only SuperAdmin and HospitalAdmin manage it.
/// </summary>
[ApiController]
[Route("api/permissions")]
[Authorize]
public sealed class PermissionsController : ControllerBase
{
    private const string Admins = "SuperAdmin,HospitalAdmin";
    private readonly IMediator _mediator;

    public PermissionsController(IMediator mediator) => _mediator = mediator;

    [HttpGet("matrix")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<PermissionMatrixDto>>> Matrix(CancellationToken ct) =>
        Ok(ApiResponse<PermissionMatrixDto>.Ok(await _mediator.Send(new GetPermissionMatrixQuery(), ct)));

    public sealed record SetRequest(string Role, string Permission, bool? Granted);

    /// <summary>Granted: true = allow, false = deny, null = back to the default.</summary>
    [HttpPut("matrix")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<PermissionCellDto>>> Set([FromBody] SetRequest r, CancellationToken ct) =>
        Ok(ApiResponse<PermissionCellDto>.Ok(await _mediator.Send(new SetRolePermissionCommand(r.Role ?? "", r.Permission ?? "", r.Granted), ct)));

    [HttpPost("matrix/reset")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<int>>> Reset(CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(new ResetPermissionsCommand(), ct)));

    /// <summary>Modules the current user was given or refused by the matrix, for the page guards.</summary>
    [HttpGet("me")]
    public async Task<ActionResult<ApiResponse<MyPermissionsDto>>> Me(CancellationToken ct) =>
        Ok(ApiResponse<MyPermissionsDto>.Ok(await _mediator.Send(new GetMyPermissionsQuery(), ct)));
}
