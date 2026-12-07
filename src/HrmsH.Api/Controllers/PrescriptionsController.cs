using HrmsH.Api.Models;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Prescriptions: write (doctor), print (PDF) and dispense (pharmacy). Rules live in the Application layer.</summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Doctor,Reception,Pharmacist,Manager,Nurse")] // reception and nurses read only
public sealed class PrescriptionsController : ControllerBase
{
    private readonly IMediator _mediator;

    public PrescriptionsController(IMediator mediator) => _mediator = mediator;

    public sealed class PrescriptionItemRequest
    {
        public int ProductId { get; init; }
        public string? Dosage { get; init; }
        public string? Frequency { get; init; }
        public string? Duration { get; init; }
        public int Quantity { get; init; }
        public string? Instructions { get; init; }
    }

    public sealed class UpsertPrescriptionRequest
    {
        public int VisitId { get; init; }
        public string? Notes { get; init; }
        public IReadOnlyList<PrescriptionItemRequest> Items { get; init; } = [];
        /// <summary>Why the doctor prescribes despite an allergy warning.</summary>
        public string? AllergyOverrideReason { get; init; }
    }

    public sealed class DispensePrescriptionRequest
    {
        public IReadOnlyList<DispenseItemRequest> Items { get; init; } = [];
        /// <summary>Required when the medicines conflict with allergies or interact with the current therapy.</summary>
        public string? SafetyOverrideReason { get; init; }
    }

    public sealed class DispenseItemRequest
    {
        public int PrescriptionItemId { get; init; }
        public int Quantity { get; init; }
    }

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<PrescriptionListItemDto>>> GetList(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? patientId = null,
        [FromQuery] int? doctorId = null,
        [FromQuery] PrescriptionStatus? status = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetPrescriptionsQuery(page, pageSize, patientId, doctorId, status, from, to, search), ct);
        return Ok(new PagedApiResponse<PrescriptionListItemDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("by-visit/{visitId:int}")]
    public async Task<ActionResult<ApiResponse<PrescriptionDto?>>> GetByVisit([FromRoute] int visitId, CancellationToken ct) =>
        Ok(ApiResponse<PrescriptionDto?>.Ok(await _mediator.Send(new GetPrescriptionByVisitQuery(visitId), ct)));

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Doctor,Manager")]
    public async Task<ActionResult<ApiResponse<PrescriptionDto>>> Upsert([FromBody] UpsertPrescriptionRequest request, CancellationToken ct)
    {
        var dto = await _mediator.Send(new UpsertPrescriptionCommand(
            request.VisitId, request.Notes,
            (request.Items ?? []).Select(i => new PrescriptionItemInput(i.ProductId, i.Dosage, i.Frequency, i.Duration, i.Quantity, i.Instructions)).ToList(),
            request.AllergyOverrideReason), ct);
        return Ok(ApiResponse<PrescriptionDto>.Ok(dto));
    }

    /// <summary>Printable A5 prescription for the patient.</summary>
    [HttpGet("{id:int}/pdf")]
    public async Task<IActionResult> Pdf([FromRoute] int id, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetPrescriptionPdfQuery(id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>Dispenses (FEFO from stock) and bills the prescription in one transaction.</summary>
    [HttpPost("{id:int}/dispense")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Pharmacist,Manager")]
    public async Task<ActionResult<ApiResponse<object>>> Dispense([FromRoute] int id, [FromBody] DispensePrescriptionRequest request, CancellationToken ct)
    {
        var invoiceId = await _mediator.Send(new DispensePrescriptionCommand(
            id, (request.Items ?? []).Select(i => new DispenseItemInput(i.PrescriptionItemId, i.Quantity)).ToList(), request.SafetyOverrideReason), ct);
        return Ok(ApiResponse<object>.Ok(new { invoiceId }));
    }
}
