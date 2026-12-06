using HrmsH.Api.Authorization;
using HrmsH.Api.Models;
using HrmsH.Application.Patients.Duplicates;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Finding patient records entered twice, warning while registering, and merging them.</summary>
[ApiController]
[Route("api/patients/duplicates")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class PatientDuplicatesController : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.HospitalAdmin + "," + SystemRoles.Manager;
    private readonly IMediator _mediator;

    public PatientDuplicatesController(IMediator mediator) => _mediator = mediator;

    /// <summary>Suggested duplicate pairs of the current hospital, strongest first.</summary>
    [HttpGet]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DuplicatePairDto>>>> List([FromQuery] int max = 200, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<DuplicatePairDto>>.Ok(await _mediator.Send(new GetDuplicatePatientsQuery(max), ct)));

    /// <summary>Existing patients matching the data typed in the registration form.</summary>
    [HttpGet("check")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PossibleDuplicateDto>>>> Check(
        [FromQuery] string? fullName, [FromQuery] DateTime? dateOfBirth, [FromQuery] string? phone, [FromQuery] string? email,
        [FromQuery] int? excludeId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PossibleDuplicateDto>>.Ok(
            await _mediator.Send(new CheckPossibleDuplicatesQuery(fullName, dateOfBirth, phone, email, excludeId), ct)));

    public sealed record PairRequest(int PatientIdA, int PatientIdB);

    /// <summary>The two records are different people; stop suggesting them.</summary>
    [HttpPost("dismiss")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<ApiResponse<object>>> Dismiss([FromBody] PairRequest r, CancellationToken ct)
    {
        await _mediator.Send(new DismissDuplicateCommand(r.PatientIdA, r.PatientIdB), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    public sealed record MergeRequest(int KeepPatientId, int MergePatientId);

    /// <summary>Moves everything of the merged record to the kept one and removes the merged record.</summary>
    [HttpPost("merge")]
    [Permission("approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<ApiResponse<MergePatientsResultDto>>> Merge([FromBody] MergeRequest r, CancellationToken ct) =>
        Ok(ApiResponse<MergePatientsResultDto>.Ok(await _mediator.Send(new MergePatientsCommand(r.KeepPatientId, r.MergePatientId), ct)));
}
