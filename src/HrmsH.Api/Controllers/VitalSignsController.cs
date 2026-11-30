using HrmsH.Api.Models;
using HrmsH.Application.Clinical;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Vital signs / observations with automatic NEWS2 scoring.</summary>
[ApiController]
[Route("api/patients/{patientId:int}/vitals")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class VitalSignsController : ControllerBase
{
    private readonly IMediator _mediator;

    public VitalSignsController(IMediator mediator) => _mediator = mediator;

    public sealed record VitalsRequest(
        int? VisitId, int? AdmissionId, DateTime? RecordedAt,
        int? RespiratoryRate, int? SpO2, bool OnSupplementalOxygen, decimal? Temperature,
        int? SystolicBp, int? DiastolicBp, int? HeartRate, Consciousness Consciousness,
        decimal? WeightKg, decimal? HeightCm, int? PainScore, decimal? BloodGlucose, string? Notes);

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<VitalSignsDto>>>> List([FromRoute] int patientId, [FromQuery] int take = 50)
        => Ok(ApiResponse<IReadOnlyList<VitalSignsDto>>.Ok(await _mediator.Send(new GetVitalSignsQuery(patientId, take))));

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse")]
    public async Task<ActionResult<ApiResponse<VitalSignsDto>>> Record([FromRoute] int patientId, [FromBody] VitalsRequest r)
        => Ok(ApiResponse<VitalSignsDto>.Ok(await _mediator.Send(new RecordVitalSignsCommand(
            patientId, r.VisitId, r.AdmissionId, r.RecordedAt, r.RespiratoryRate, r.SpO2, r.OnSupplementalOxygen,
            r.Temperature, r.SystolicBp, r.DiastolicBp, r.HeartRate, r.Consciousness, r.WeightKg, r.HeightCm,
            r.PainScore, r.BloodGlucose, r.Notes))));
}
