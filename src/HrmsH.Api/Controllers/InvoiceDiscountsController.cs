using HrmsH.Api.Models;
using HrmsH.Application.Billing.Discounts;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Invoice discounts: within the role limit they apply at once, above it a manager approves them.</summary>
[ApiController]
[Route("api/invoice-discounts")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Finance,Reception,Pharmacist")]
public sealed class InvoiceDiscountsController : ControllerBase
{
    private const string Approvers = "SuperAdmin,HospitalAdmin,Manager";
    private readonly IMediator _mediator;

    public InvoiceDiscountsController(IMediator mediator) => _mediator = mediator;

    [HttpGet("invoice/{invoiceId:int}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InvoiceDiscountDto>>>> ForInvoice(int invoiceId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<InvoiceDiscountDto>>.Ok(await _mediator.Send(new GetInvoiceDiscountsQuery(invoiceId), ct)));

    [HttpGet("my-limit")]
    public async Task<ActionResult<ApiResponse<DiscountLimitDto>>> MyLimit([FromQuery] int? invoiceId, CancellationToken ct) =>
        Ok(ApiResponse<DiscountLimitDto>.Ok(await _mediator.Send(new GetMyDiscountLimitQuery(invoiceId), ct)));

    [HttpGet("requests")]
    [Authorize(Roles = Approvers)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InvoiceDiscountDto>>>> Requests([FromQuery] bool pendingOnly = true, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<InvoiceDiscountDto>>.Ok(await _mediator.Send(new GetDiscountRequestsQuery(pendingOnly), ct)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<InvoiceDiscountDto>>> Request([FromBody] RequestInvoiceDiscountCommand body, CancellationToken ct) =>
        Ok(ApiResponse<InvoiceDiscountDto>.Ok(await _mediator.Send(body, ct)));

    public sealed record DecisionRequest(bool Approve, string? Note);

    [HttpPost("{id:int}/decide")]
    [Authorize(Roles = Approvers)]
    public async Task<ActionResult<ApiResponse<InvoiceDiscountDto>>> Decide(int id, [FromBody] DecisionRequest body, CancellationToken ct) =>
        Ok(ApiResponse<InvoiceDiscountDto>.Ok(await _mediator.Send(new DecideInvoiceDiscountCommand(id, body.Approve, body.Note), ct)));
}
