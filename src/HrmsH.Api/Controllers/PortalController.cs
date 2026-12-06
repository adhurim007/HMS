using HrmsH.Api.Models;
using HrmsH.Application.Portal;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Patient portal. Only the Patient role gets in (staff roles do not: this is the patient's own view), and every
/// handler takes the patient from the token. Activation is the only anonymous call and is rate-limited like login.
/// </summary>
[ApiController]
[Route("api/portal")]
[Authorize(Roles = SystemRoles.Patient)]
public sealed class PortalController : ControllerBase
{
    private readonly IMediator _mediator;

    public PortalController(IMediator mediator) => _mediator = mediator;

    public sealed record ActivateRequest(string MedicalRecordNumber, DateOnly DateOfBirth, string Code, string Email, string Password);

    /// <summary>Creates the patient's account from the one-time code handed out by the reception desk.</summary>
    [HttpPost("activate")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<object>>> Activate([FromBody] ActivateRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new ActivatePortalAccountCommand(
            request.MedicalRecordNumber ?? "", request.DateOfBirth, request.Code ?? "", request.Email ?? "", request.Password ?? ""), ct);
        return result.Succeeded
            ? Ok(ApiResponse<object>.Ok(new { }))
            : BadRequest(ApiResponse<object>.Fail(result.Error ?? "Activation failed."));
    }

    [HttpGet("overview")]
    public async Task<ActionResult<ApiResponse<PortalOverviewDto>>> Overview(CancellationToken ct) =>
        Ok(ApiResponse<PortalOverviewDto>.Ok(await _mediator.Send(new GetPortalOverviewQuery(), ct)));

    [HttpGet("appointments")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalAppointmentDto>>>> Appointments(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalAppointmentDto>>.Ok(await _mediator.Send(new GetPortalAppointmentsQuery(), ct)));

    public sealed record BookRequest(int DoctorId, DateTime Start, string? Reason);

    [HttpPost("appointments")]
    public async Task<ActionResult<ApiResponse<PortalAppointmentDto>>> Book([FromBody] BookRequest request, CancellationToken ct) =>
        Ok(ApiResponse<PortalAppointmentDto>.Ok(await _mediator.Send(new BookPortalAppointmentCommand(request.DoctorId, request.Start, request.Reason), ct)));

    [HttpPost("appointments/{id:int}/cancel")]
    public async Task<ActionResult<ApiResponse<object>>> Cancel(int id, CancellationToken ct)
    {
        await _mediator.Send(new CancelPortalAppointmentCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("doctors")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalDoctorDto>>>> Doctors(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalDoctorDto>>.Ok(await _mediator.Send(new GetPortalDoctorsQuery(), ct)));

    [HttpGet("doctors/{id:int}/slots")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalSlotDto>>>> Slots(int id, [FromQuery] DateOnly from, [FromQuery] int days = 7, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<PortalSlotDto>>.Ok(await _mediator.Send(new GetPortalSlotsQuery(id, from, days), ct)));

    [HttpGet("visits")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalVisitDto>>>> Visits(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalVisitDto>>.Ok(await _mediator.Send(new GetPortalVisitsQuery(), ct)));

    [HttpGet("results")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalLabOrderDto>>>> Results(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalLabOrderDto>>.Ok(await _mediator.Send(new GetPortalLabResultsQuery(), ct)));

    [HttpGet("prescriptions")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalPrescriptionDto>>>> Prescriptions(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalPrescriptionDto>>.Ok(await _mediator.Send(new GetPortalPrescriptionsQuery(), ct)));

    [HttpGet("invoices")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalInvoiceDto>>>> Invoices(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalInvoiceDto>>.Ok(await _mediator.Send(new GetPortalInvoicesQuery(), ct)));

    /// <summary>PDF of one of the patient's own documents: kind = lab-report, prescription or invoice.</summary>
    [HttpGet("documents/{kind}/{id:int}")]
    public async Task<IActionResult> Document(string kind, int id, CancellationToken ct)
    {
        PortalDocumentKind? k = kind.ToLowerInvariant() switch
        {
            "lab-report" => PortalDocumentKind.LabReport,
            "prescription" => PortalDocumentKind.Prescription,
            "invoice" => PortalDocumentKind.Invoice,
            _ => null
        };
        if (k is null) return NotFound(ApiResponse<object>.Fail("Unknown document type."));
        var pdf = await _mediator.Send(new GetPortalDocumentQuery(k.Value, id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    public sealed record ProfileRequest(string? Phone, string? Email, string? Address);

    [HttpPut("profile")]
    public async Task<ActionResult<ApiResponse<object>>> UpdateProfile([FromBody] ProfileRequest request, CancellationToken ct)
    {
        await _mediator.Send(new UpdatePortalProfileCommand(request.Phone, request.Email, request.Address), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
    // ───────────── family, notices, messages ─────────────

    /// <summary>The account holder and the family members whose records they may open (send X-Portal-Patient to switch).</summary>
    [HttpGet("family")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalFamilyMemberDto>>>> Family(CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst(HrmsH.Api.Middlewares.PortalActingPatientMiddleware.AccountPatientClaim)?.Value, out var account))
            return Forbid();
        return Ok(ApiResponse<IReadOnlyList<PortalFamilyMemberDto>>.Ok(await _mediator.Send(new GetPortalFamilyQuery(account), ct)));
    }

    [HttpGet("notices")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalNoticeDto>>>> Notices(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalNoticeDto>>.Ok(await _mediator.Send(new GetPortalNoticesQuery(), ct)));

    [HttpGet("messages")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalThreadDto>>>> Threads(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalThreadDto>>.Ok(await _mediator.Send(new GetMyPortalThreadsQuery(), ct)));

    [HttpGet("messages/{id:int}")]
    public async Task<ActionResult<ApiResponse<PortalThreadDetailDto>>> Thread(int id, CancellationToken ct) =>
        Ok(ApiResponse<PortalThreadDetailDto>.Ok(await _mediator.Send(new GetMyPortalThreadQuery(id), ct)));

    public sealed record StartThreadRequest(HrmsH.Domain.Patients.PortalThreadCategory Category, string Subject, string Body, int? DoctorId);

    [HttpPost("messages")]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<object>>> StartThread([FromBody] StartThreadRequest request, CancellationToken ct)
    {
        var id = await _mediator.Send(new StartPortalThreadCommand(request.Category, request.Subject ?? "", request.Body ?? "", request.DoctorId), ct);
        return Ok(ApiResponse<object>.Ok(new { id }));
    }

    public sealed record ReplyRequest(string Body);

    [HttpPost("messages/{id:int}/reply")]
    public async Task<ActionResult<ApiResponse<PortalMessageDto>>> Reply(int id, [FromBody] ReplyRequest request, CancellationToken ct) =>
        Ok(ApiResponse<PortalMessageDto>.Ok(await _mediator.Send(new ReplyPortalThreadCommand(id, request.Body ?? ""), ct)));
}
