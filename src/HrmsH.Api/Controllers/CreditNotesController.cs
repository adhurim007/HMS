using HrmsH.Api.Authorization;
using HrmsH.Api.Models;
using HrmsH.Application.Billing.CreditNotes;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Credit notes: correcting issued invoices and refunding what was overpaid.</summary>
[ApiController]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Finance,Manager")]
public sealed class CreditNotesController : ControllerBase
{
    private const string Issuers = "SuperAdmin,HospitalAdmin,Finance,Manager";
    private readonly IMediator _mediator;

    public CreditNotesController(IMediator mediator) => _mediator = mediator;

    /// <summary>Lines that can still be credited and the credit notes already issued for the invoice.</summary>
    [HttpGet("api/invoices/{invoiceId:int}/credit")]
    public async Task<ActionResult<ApiResponse<InvoiceCreditInfoDto>>> Info(int invoiceId, CancellationToken ct) =>
        Ok(ApiResponse<InvoiceCreditInfoDto>.Ok(await _mediator.Send(new GetInvoiceCreditInfoQuery(invoiceId), ct)));

    public sealed record IssueRequest(string Reason, bool FullCredit, IReadOnlyList<CreditLineInput>? Lines, string? RefundMethod);

    [HttpPost("api/invoices/{invoiceId:int}/credit-notes")]
    [Permission("approve")]
    [Authorize(Roles = Issuers)]
    public async Task<ActionResult<ApiResponse<CreditNoteDto>>> Issue(int invoiceId, [FromBody] IssueRequest r, CancellationToken ct) =>
        Ok(ApiResponse<CreditNoteDto>.Ok(await _mediator.Send(new IssueCreditNoteCommand(invoiceId, r.Reason ?? "", r.FullCredit, r.Lines, r.RefundMethod), ct)));

    [HttpGet("api/credit-notes/{id:int}/pdf")]
    public async Task<IActionResult> Pdf(int id, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetCreditNotePdfQuery(id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }
}
