using HrmsH.Api.Auth;
using HrmsH.Api.Models;
using HrmsH.Application.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Sessions and the login log. Everyone sees and ends their own; administrators see those of their hospital
/// (checked in the handlers, so this controller is not in the permission matrix).
/// </summary>
[ApiController]
[Route("api/account-security")]
[Authorize]
public sealed class AccountSecurityController : ControllerBase
{
    private readonly IMediator _mediator;
    public AccountSecurityController(IMediator mediator) => _mediator = mediator;

    private string? CurrentSession => User.FindFirst(SessionValidator.ClaimType)?.Value;

    [HttpGet("sessions")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SessionDto>>>> Sessions([FromQuery] int? userId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SessionDto>>.Ok(await _mediator.Send(new GetSessionsQuery(userId, CurrentSession), ct)));

    [HttpDelete("sessions/{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> Revoke(int id, CancellationToken ct)
    {
        await _mediator.Send(new RevokeSessionCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Signs out everywhere: one's own other sessions (this one stays), or every session of a user (administrators).</summary>
    [HttpPost("sessions/revoke-all")]
    public async Task<ActionResult<ApiResponse<int>>> RevokeAll([FromQuery] int? userId, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(new RevokeAllSessionsCommand(userId, CurrentSession), ct)));

    [HttpGet("login-attempts")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LoginAttemptDto>>>> Attempts([FromQuery] int? userId, [FromQuery] bool failedOnly = false,
        [FromQuery] int days = 7, [FromQuery] string? search = null, [FromQuery] bool mine = false, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<LoginAttemptDto>>.Ok(await _mediator.Send(new GetLoginAttemptsQuery(userId, failedOnly, days, search, mine), ct)));

    [HttpGet("overview")]
    public async Task<ActionResult<ApiResponse<SecurityOverviewDto>>> Overview(CancellationToken ct) =>
        Ok(ApiResponse<SecurityOverviewDto>.Ok(await _mediator.Send(new GetSecurityOverviewQuery(), ct)));
}
