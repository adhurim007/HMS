using HrmsH.Api.Models;
using HrmsH.Application.Billing.Invoices.Dtos;
using HrmsH.Application.Billing.Payments;
using HrmsH.Application.Billing.Payments.Commands;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Finance,Manager,Pharmacist")] // the pharmacist: pharmacy invoices only (PaymentRules)
public sealed class PaymentsController : ControllerBase
{
    private readonly IMediator _mediator;

    public PaymentsController(IMediator mediator) => _mediator = mediator;

    /// <summary>Printable A5 payment receipt (PDF).</summary>
    [HttpGet("{id:int}/receipt")]
    public async Task<IActionResult> GetReceipt([FromRoute] int id)
    {
        var pdf = await _mediator.Send(new HrmsH.Application.Billing.Documents.GetPaymentReceiptPdfQuery(id));
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>Payments of one invoice, and what the patient still owes on it.</summary>
    [HttpGet("invoice/{invoiceId:int}")]
    public async Task<ActionResult<ApiResponse<InvoicePaymentsDto>>> GetForInvoice([FromRoute] int invoiceId) =>
        Ok(ApiResponse<InvoicePaymentsDto>.Ok(await _mediator.Send(new GetInvoicePaymentsQuery(invoiceId))));

    public sealed record ReversePaymentRequest(string? Reason);

    /// <summary>Takes back a payment recorded by mistake (an equal negative payment is booked).</summary>
    [HttpPost("{id:int}/reverse")]
    public async Task<ActionResult<ApiResponse<PaymentDto>>> Reverse([FromRoute] int id, [FromBody] ReversePaymentRequest request) =>
        Ok(ApiResponse<PaymentDto>.Ok(await _mediator.Send(new ReversePaymentCommand(id, request.Reason ?? ""))));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<PaymentDto>>> AddPayment([FromBody] AddPaymentCommand command)
    {
        var dto = await _mediator.Send(command);
        return Ok(ApiResponse<PaymentDto>.Ok(dto));
    }
}
