using HrmsH.Api.Models;
using HrmsH.Application.Clinical.Triage;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Colour triage of patients waiting in the queue.</summary>
[ApiController]
[Route("api/triage")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class TriageController : ControllerBase
{
    private const string Triagers = "SuperAdmin,HospitalAdmin,Manager,Nurse,Doctor";
    private readonly IMediator _mediator;

    public TriageController(IMediator mediator) => _mediator = mediator;

    public sealed record SuggestRequest(int? PatientId, TriageInput Input);

    /// <summary>Suggested level for the observations typed so far (nothing is saved).</summary>
    [HttpPost("suggest")]
    [Authorize(Roles = Triagers)]
    public async Task<ActionResult<ApiResponse<TriageSuggestionDto>>> Suggest([FromBody] SuggestRequest r, CancellationToken ct) =>
        Ok(ApiResponse<TriageSuggestionDto>.Ok(await _mediator.Send(new SuggestTriageQuery(r.PatientId, r.Input), ct)));

    public sealed record TriageRequest(string ChiefComplaint, TriageInput Input, TriageLevel? Level, string? OverrideReason, string? Notes);

    /// <summary>Saves the triage of a queue ticket and moves it to its colour band.</summary>
    [HttpPost("tickets/{ticketId:int}")]
    [Authorize(Roles = Triagers)]
    public async Task<ActionResult<ApiResponse<TriageAssessmentDto>>> Triage(int ticketId, [FromBody] TriageRequest r, CancellationToken ct) =>
        Ok(ApiResponse<TriageAssessmentDto>.Ok(await _mediator.Send(
            new TriageQueueTicketCommand(ticketId, r.ChiefComplaint ?? "", r.Input, r.Level, r.OverrideReason, r.Notes), ct)));

    /// <summary>Latest triage assessments of a patient.</summary>
    [HttpGet("patients/{patientId:int}")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TriageAssessmentDto>>>> ForPatient(int patientId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TriageAssessmentDto>>.Ok(await _mediator.Send(new GetPatientTriageQuery(patientId), ct)));
}
