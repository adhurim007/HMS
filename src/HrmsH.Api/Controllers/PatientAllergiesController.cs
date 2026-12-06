using HrmsH.Api.Models;
using HrmsH.Application.Clinical.Allergies;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Structured allergies of a patient, and the allergy check used while prescribing.</summary>
[ApiController]
[Route("api/patients/{patientId:int}/allergies")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class PatientAllergiesController : ControllerBase
{
    private const string Editors = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse,Reception,Pharmacist";
    private readonly IMediator _mediator;

    public PatientAllergiesController(IMediator mediator) => _mediator = mediator;

    public sealed record AllergyRequest(string Substance, AllergyCategory Category, AllergySeverity Severity, string? Reaction, string? Notes, bool IsActive = true);

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PatientAllergyDto>>>> List(int patientId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PatientAllergyDto>>.Ok(await _mediator.Send(new GetPatientAllergiesQuery(patientId), ct)));

    [HttpPost]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<ApiResponse<PatientAllergyDto>>> Add(int patientId, [FromBody] AllergyRequest r, CancellationToken ct) =>
        Ok(ApiResponse<PatientAllergyDto>.Ok(await _mediator.Send(new SavePatientAllergyCommand(null, patientId, r.Substance ?? "", r.Category, r.Severity, r.Reaction, r.Notes, r.IsActive), ct)));

    [HttpPut("{id:int}")]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<ApiResponse<PatientAllergyDto>>> Update(int patientId, int id, [FromBody] AllergyRequest r, CancellationToken ct) =>
        Ok(ApiResponse<PatientAllergyDto>.Ok(await _mediator.Send(new SavePatientAllergyCommand(id, patientId, r.Substance ?? "", r.Category, r.Severity, r.Reaction, r.Notes, r.IsActive), ct)));

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(int patientId, int id, CancellationToken ct)
    {
        await _mediator.Send(new DeletePatientAllergyCommand(patientId, id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    public sealed record CheckRequest(IReadOnlyList<int> ProductIds);

    /// <summary>Which of these medicines conflict with the patient's allergies (live check in the prescription form).</summary>
    [HttpPost("check")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AllergyConflictDto>>>> Check(int patientId, [FromBody] CheckRequest r, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<AllergyConflictDto>>.Ok(await _mediator.Send(new CheckAllergiesQuery(patientId, r.ProductIds ?? []), ct)));

    public sealed record SafetyCheckRequest(IReadOnlyList<int> ProductIds, int? ExcludePrescriptionId);

    /// <summary>Allergy conflicts and interactions (within the medicines and with the current therapy): prescribing, dispensing, selling.</summary>
    [HttpPost("safety-check")]
    public async Task<ActionResult<ApiResponse<MedicationSafetyReport>>> SafetyCheck(int patientId, [FromBody] SafetyCheckRequest r, CancellationToken ct) =>
        Ok(ApiResponse<MedicationSafetyReport>.Ok(await _mediator.Send(new CheckMedicationSafetyQuery(patientId, r.ProductIds ?? [], r.ExcludePrescriptionId), ct)));
}
