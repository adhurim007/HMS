using HrmsH.Api.Models;
using HrmsH.Application.Clinical.Documents;
using HrmsH.Domain.Clinical;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Medical certificates (sick leave, fitness, school excuse) and referral letters. Doctors issue them; reception can
/// print them and record a referral's progress. Each printed document carries a code that anyone can verify.
/// </summary>
[ApiController]
[Route("api/clinical-documents")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse,Reception")]
public sealed class ClinicalDocumentsController : ControllerBase
{
    private readonly IMediator _mediator;

    public ClinicalDocumentsController(IMediator mediator) => _mediator = mediator;

    [HttpGet("patients/{patientId:int}")]
    public async Task<ActionResult<ApiResponse<PatientClinicalDocumentsDto>>> ForPatient(int patientId, CancellationToken ct) =>
        Ok(ApiResponse<PatientClinicalDocumentsDto>.Ok(await _mediator.Send(new GetPatientClinicalDocumentsQuery(patientId), ct)));

    [HttpPost("certificates")]
    [Authorize(Roles = "Doctor")]
    public async Task<ActionResult<ApiResponse<MedicalCertificateDto>>> IssueCertificate([FromBody] IssueMedicalCertificateCommand command, CancellationToken ct) =>
        Ok(ApiResponse<MedicalCertificateDto>.Ok(await _mediator.Send(command, ct)));

    public sealed record ReasonRequest(string Reason);

    [HttpPost("certificates/{id:int}/cancel")]
    [Authorize(Roles = "Doctor,SuperAdmin,HospitalAdmin,Manager")]
    public async Task<ActionResult<ApiResponse<object>>> CancelCertificate(int id, [FromBody] ReasonRequest request, CancellationToken ct)
    {
        await _mediator.Send(new CancelMedicalCertificateCommand(id, request.Reason ?? ""), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("certificates/{id:int}/pdf")]
    public async Task<IActionResult> CertificatePdf(int id, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetClinicalDocumentPdfQuery(ClinicalDocumentKind.Certificate, id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpPost("referrals")]
    [Authorize(Roles = "Doctor")]
    public async Task<ActionResult<ApiResponse<ReferralDto>>> IssueReferral([FromBody] IssueReferralCommand command, CancellationToken ct) =>
        Ok(ApiResponse<ReferralDto>.Ok(await _mediator.Send(command, ct)));

    public sealed record StatusRequest(ReferralStatus Status, string? Note);

    /// <summary>Scheduled at the other side, completed (findings received) or withdrawn.</summary>
    [HttpPost("referrals/{id:int}/status")]
    [Authorize(Roles = "Doctor,Reception,SuperAdmin,HospitalAdmin,Manager")]
    public async Task<ActionResult<ApiResponse<ReferralDto>>> ReferralStatus(int id, [FromBody] StatusRequest request, CancellationToken ct) =>
        Ok(ApiResponse<ReferralDto>.Ok(await _mediator.Send(new UpdateReferralStatusCommand(id, request.Status, request.Note), ct)));

    [HttpGet("referrals/{id:int}/pdf")]
    public async Task<IActionResult> ReferralPdf(int id, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetClinicalDocumentPdfQuery(ClinicalDocumentKind.Referral, id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>Public check of a printed document by its code (employers, schools, other clinics). No medical details.</summary>
    [HttpGet("verify/{code}")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<DocumentVerificationDto>>> Verify(string code, CancellationToken ct) =>
        Ok(ApiResponse<DocumentVerificationDto>.Ok(await _mediator.Send(new VerifyClinicalDocumentQuery(code), ct)));
}
