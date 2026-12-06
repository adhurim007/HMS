using HrmsH.Api.Models;
using HrmsH.Application.Billing.Fiscal;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Fiscal receipts of payments (module "billing").</summary>
[ApiController]
[Route("api/fiscal")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Finance,Reception")]
public sealed class FiscalController : ControllerBase
{
    private readonly IMediator _mediator;
    public FiscalController(IMediator mediator) => _mediator = mediator;

    [HttpGet("settings")]
    public async Task<ActionResult<ApiResponse<FiscalSettingsDto>>> Settings(CancellationToken ct) =>
        Ok(ApiResponse<FiscalSettingsDto>.Ok(await _mediator.Send(new GetFiscalSettingsQuery(), ct)));

    public sealed record ModeRequest(FiscalMode Mode);

    [HttpPut("settings")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
    [HrmsH.Api.Authorization.Permission("administration.edit")]
    public async Task<ActionResult<ApiResponse<FiscalSettingsDto>>> SetMode([FromBody] ModeRequest r, CancellationToken ct) =>
        Ok(ApiResponse<FiscalSettingsDto>.Ok(await _mediator.Send(new SetFiscalModeCommand(r.Mode), ct)));

    [HttpGet("payments")]
    public async Task<ActionResult<ApiResponse<FiscalDayDto>>> Payments([FromQuery] DateOnly? date, [FromQuery] bool missingOnly = false, CancellationToken ct = default) =>
        Ok(ApiResponse<FiscalDayDto>.Ok(await _mediator.Send(new GetFiscalPaymentsQuery(date, missingOnly), ct)));

    public sealed record IssueRequest(string? Number, string? CorrectionReason);

    [HttpPost("payments/{paymentId:int}/receipt")]
    public async Task<ActionResult<ApiResponse<object>>> Issue(int paymentId, [FromBody] IssueRequest r, CancellationToken ct) =>
        Ok(ApiResponse<object>.Ok(new { fiscalNumber = await _mediator.Send(new IssueFiscalReceiptCommand(paymentId, r.Number, r.CorrectionReason), ct) }));
}
