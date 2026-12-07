using HrmsH.Api.Authorization;
using HrmsH.Api.Models;
using HrmsH.Application.Diagnostics.Documents;
using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Domain.Diagnostics;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Laboratory workflow: order → payment → sample → processing → results → validation → delivery (or re-test).
/// All rules live in <see cref="HrmsH.Application.Diagnostics.Laboratory"/>; this controller only maps HTTP to MediatR.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Doctor,Nurse,Manager,Laboratory,Laboratori,laboratory,laboratori")]
public sealed class LaboratoryController : ControllerBase
{
    private readonly IMediator _mediator;

    public LaboratoryController(IMediator mediator) => _mediator = mediator;

    public sealed class CreateLaboratoryOrderRequest
    {
        public int PatientId { get; set; }
        public int? VisitId { get; set; }
        public int? ReferringDoctorId { get; set; }
        public string? ClinicalIndication { get; set; }
        public LabPriority Priority { get; set; } = LabPriority.Normal;
        public List<CreateLaboratoryOrderItemRequest> Items { get; set; } = [];
    }

    public sealed class CreateLaboratoryOrderItemRequest
    {
        public int DiagnosticTestId { get; set; }
        public string? Notes { get; set; }
    }

    public sealed class MarkOrderPaidRequest
    {
        public string? PaymentMethod { get; set; }
    }

    public sealed class CreateSampleRequest
    {
        public string SampleType { get; set; } = string.Empty;
        public DateTime? CollectedAt { get; set; }
        public int CollectedById { get; set; }
        /// <summary>Empty = automatic barcode.</summary>
        public string? SampleBarcode { get; set; }
    }

    public sealed class AddResultRequest
    {
        public int LaboratoryOrderItemId { get; set; }
        public int LaboratorySampleId { get; set; }
        public string Value { get; set; } = string.Empty;
        public string? Unit { get; set; }
        public string? ReferenceRange { get; set; }
        public LaboratoryResultFlag Flag { get; set; } = LaboratoryResultFlag.Normal;
        public int EnteredById { get; set; }
    }

    public sealed class ValidateResultsRequest
    {
        public int ValidatedById { get; set; }
    }

    [HttpGet("collectors")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LaboratoryCollectorDto>>>> GetCollectors(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LaboratoryCollectorDto>>.Ok(await _mediator.Send(new GetLaboratoryCollectorsQuery(), ct)));

    [HttpPost("orders")]
    [Authorize(Roles = "Doctor,Reception,Laboratory,Laboratori,Manager,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<LaboratoryOrderDto>>> CreateOrder([FromBody] CreateLaboratoryOrderRequest request, CancellationToken ct)
    {
        var order = await _mediator.Send(new CreateLaboratoryOrderCommand(
            request.PatientId, request.VisitId, request.ReferringDoctorId, request.ClinicalIndication, request.Priority,
            request.Items.Select(i => new LaboratoryOrderItemInput(i.DiagnosticTestId, i.Notes)).ToList()), ct);
        return Ok(ApiResponse<LaboratoryOrderDto>.Ok(order));
    }

    [HttpGet("orders")]
    public async Task<ActionResult<PagedApiResponse<LaboratoryOrderDto>>> GetOrders(
        [FromQuery] int? patientId = null,
        [FromQuery] int? visitId = null,
        [FromQuery] int? doctorId = null,
        [FromQuery] LaboratoryOrderStatus? status = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetLaboratoryOrdersQuery(patientId, visitId, doctorId, status, from, to, page, pageSize), ct);
        return Ok(new PagedApiResponse<LaboratoryOrderDto> { Success = true, TotalCount = result.TotalCount, Items = result.Items });
    }

    [HttpPut("orders/{orderId:int}/mark-paid")]
    [Authorize(Roles = "Reception,Laboratory,Laboratori,Manager,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<object>>> MarkPaid([FromRoute] int orderId, [FromBody] MarkOrderPaidRequest request, CancellationToken ct)
    {
        await _mediator.Send(new MarkLaboratoryOrderPaidCommand(orderId, request.PaymentMethod), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpPost("orders/{orderId:int}/samples")]
    [Authorize(Roles = "Laboratory,Laboratori,Nurse,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<LaboratorySampleDto>>> CreateSample([FromRoute] int orderId, [FromBody] CreateSampleRequest request, CancellationToken ct)
    {
        var sample = await _mediator.Send(new CollectLaboratorySampleCommand(
            orderId, request.SampleType ?? string.Empty, request.CollectedAt, request.CollectedById, request.SampleBarcode), ct);
        return Ok(ApiResponse<LaboratorySampleDto>.Ok(sample));
    }

    public sealed record CollectAllRequest(int CollectedById);

    /// <summary>One tube per specimen type the order needs, with automatic barcodes (then print the labels).</summary>
    [HttpPost("orders/{orderId:int}/samples/collect-all")]
    [Authorize(Roles = "Laboratory,Laboratori,Nurse,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LaboratorySampleDto>>>> CollectAll([FromRoute] int orderId, [FromBody] CollectAllRequest request, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LaboratorySampleDto>>.Ok(await _mediator.Send(new CollectAllSamplesCommand(orderId, request.CollectedById), ct)));

    /// <summary>50 × 30 mm Code 128 labels for the order's tubes (or one tube).</summary>
    [HttpGet("orders/{orderId:int}/labels")]
    public async Task<IActionResult> Labels([FromRoute] int orderId, [FromQuery] int? sampleId, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetSampleLabelsPdfQuery(orderId, sampleId), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>What a scanned tube barcode belongs to.</summary>
    [HttpGet("samples/scan/{barcode}")]
    public async Task<ActionResult<ApiResponse<ScannedSampleDto>>> Scan([FromRoute] string barcode, CancellationToken ct) =>
        Ok(ApiResponse<ScannedSampleDto>.Ok(await _mediator.Send(new ScanSampleQuery(barcode), ct)));

    /// <summary>Lab reception: mark the scanned tube as received.</summary>
    [HttpPost("samples/scan/{barcode}/receive")]
    [Authorize(Roles = "Laboratory,Laboratori,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<ScannedSampleDto>>> Receive([FromRoute] string barcode, CancellationToken ct) =>
        Ok(ApiResponse<ScannedSampleDto>.Ok(await _mediator.Send(new ReceiveSampleCommand(barcode), ct)));

    public sealed record RejectRequest(string Reason);

    /// <summary>Reject an unusable tube; the order goes to re-test.</summary>
    [HttpPost("samples/scan/{barcode}/reject")]
    [Authorize(Roles = "Laboratory,Laboratori,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<ScannedSampleDto>>> Reject([FromRoute] string barcode, [FromBody] RejectRequest request, CancellationToken ct) =>
        Ok(ApiResponse<ScannedSampleDto>.Ok(await _mediator.Send(new RejectSampleCommand(barcode, request.Reason ?? ""), ct)));

    [HttpPut("orders/{orderId:int}/start-processing")]
    [Authorize(Roles = "Laboratory,Laboratori,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<object>>> StartProcessing([FromRoute] int orderId, CancellationToken ct)
    {
        await _mediator.Send(new StartLaboratoryProcessingCommand(orderId), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Enters (or corrects) one result. Returns the updated order; a numeric value outside the reference range is flagged automatically.</summary>
    [HttpPost("orders/{orderId:int}/results")]
    [Authorize(Roles = "Laboratory,Laboratori,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<LaboratoryOrderDto>>> AddResult([FromRoute] int orderId, [FromBody] AddResultRequest request, CancellationToken ct)
    {
        var order = await _mediator.Send(new EnterLaboratoryResultCommand(
            orderId, request.LaboratoryOrderItemId, request.LaboratorySampleId, request.Value ?? string.Empty, request.Unit,
            request.ReferenceRange, request.Flag, request.EnteredById), ct);
        return Ok(ApiResponse<LaboratoryOrderDto>.Ok(order));
    }

    [HttpPut("orders/{orderId:int}/validate")]
    [Permission("approve")]
    [Authorize(Roles = "Laboratory,Laboratori,Manager,SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<object>>> ValidateResults([FromRoute] int orderId, [FromBody] ValidateResultsRequest request, CancellationToken ct)
    {
        await _mediator.Send(new ValidateLaboratoryResultsCommand(orderId, request.ValidatedById), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpPut("orders/{orderId:int}/deliver")]
    [Authorize(Roles = "Reception,Doctor,Laboratory,Laboratori,Manager,SuperAdmin,HospitalAdmin")]
    public Task<ActionResult<ApiResponse<object>>> Deliver([FromRoute] int orderId, CancellationToken ct) =>
        Transition(orderId, LaboratoryOrderTransition.Deliver, ct);

    [HttpPut("orders/{orderId:int}/cancel")]
    [Authorize(Roles = "Doctor,Reception,Manager,SuperAdmin,HospitalAdmin")]
    public Task<ActionResult<ApiResponse<object>>> Cancel([FromRoute] int orderId, CancellationToken ct) =>
        Transition(orderId, LaboratoryOrderTransition.Cancel, ct);

    [HttpPut("orders/{orderId:int}/retest")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Doctor,Nurse,Manager,Laboratory,Laboratori,laboratory,laboratori")]
    public Task<ActionResult<ApiResponse<object>>> Retest([FromRoute] int orderId, CancellationToken ct) =>
        Transition(orderId, LaboratoryOrderTransition.Retest, ct);

    /// <summary>Printable laboratory results report (PDF); "PRELIMINARY" until validated.</summary>
    [HttpGet("orders/{orderId:int}/report")]
    [Authorize(Roles = "Laboratory,Laboratori,Doctor,Reception,Nurse,Manager,SuperAdmin,HospitalAdmin")]
    public async Task<IActionResult> Report([FromRoute] int orderId, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetLabReportPdfQuery(orderId), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpGet("patient-history/{patientId:int}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PatientLabHistoryRowDto>>>> GetPatientHistory([FromRoute] int patientId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PatientLabHistoryRowDto>>.Ok(await _mediator.Send(new GetPatientLabHistoryQuery(patientId), ct)));

    private async Task<ActionResult<ApiResponse<object>>> Transition(int orderId, LaboratoryOrderTransition transition, CancellationToken ct)
    {
        await _mediator.Send(new ChangeLaboratoryOrderStatusCommand(orderId, transition), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
