using HrmsH.Api.Models;
using HrmsH.Application.Portal;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Staff inbox for messages from the patient portal (module "patients"). Doctors see what is addressed to them.</summary>
[ApiController]
[Route("api/portal-messages")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class PortalMessagesController : ControllerBase
{
    private readonly IMediator _mediator;
    public PortalMessagesController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalThreadDto>>>> Inbox([FromQuery] PortalThreadStatus? status, [FromQuery] bool all = false,
        [FromQuery] bool unreadOnly = false, [FromQuery] int? patientId = null, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<PortalThreadDto>>.Ok(await _mediator.Send(
            new GetPortalInboxQuery(all ? null : status ?? PortalThreadStatus.Open, unreadOnly, patientId), ct)));

    [HttpGet("unread-count")]
    public async Task<ActionResult<ApiResponse<int>>> UnreadCount(CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(new GetPortalInboxCountQuery(), ct)));

    [HttpGet("doctors")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PortalDoctorDto>>>> Doctors(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<PortalDoctorDto>>.Ok(await _mediator.Send(new GetPortalAssignableDoctorsQuery(), ct)));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<PortalThreadDetailDto>>> Get(int id, CancellationToken ct) =>
        Ok(ApiResponse<PortalThreadDetailDto>.Ok(await _mediator.Send(new GetPortalInboxThreadQuery(id), ct)));

    public sealed record AnswerRequest(string Body, bool Close);

    [HttpPost("{id:int}/answer")]
    public async Task<ActionResult<ApiResponse<PortalMessageDto>>> Answer(int id, [FromBody] AnswerRequest request, CancellationToken ct) =>
        Ok(ApiResponse<PortalMessageDto>.Ok(await _mediator.Send(new AnswerPortalThreadCommand(id, request.Body ?? "", request.Close), ct)));

    public sealed record StatusRequest(PortalThreadStatus Status);

    [HttpPost("{id:int}/status")]
    public async Task<ActionResult<ApiResponse<object>>> SetStatus(int id, [FromBody] StatusRequest request, CancellationToken ct)
    {
        await _mediator.Send(new SetPortalThreadStatusCommand(id, request.Status), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    public sealed record AssignRequest(int? DoctorId);

    [HttpPost("{id:int}/assign")]
    public async Task<ActionResult<ApiResponse<object>>> Assign(int id, [FromBody] AssignRequest request, CancellationToken ct)
    {
        await _mediator.Send(new AssignPortalThreadCommand(id, request.DoctorId), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}

/// <summary>Family access to the portal, set up at the desk (module "patients").</summary>
[ApiController]
[Route("api/patients/{patientId:int}/portal-family")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class PortalFamilyController : ControllerBase
{
    private const string DeskRoles = SystemRoles.SuperAdmin + "," + SystemRoles.HospitalAdmin + "," + SystemRoles.Manager + "," + SystemRoles.Reception;

    private readonly IMediator _mediator;
    public PortalFamilyController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FamilyLinkDto>>>> Get(int patientId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<FamilyLinkDto>>.Ok(await _mediator.Send(new GetFamilyLinksQuery(patientId), ct)));

    public sealed record AddRequest(string DependentMedicalRecordNumber, string Relationship);

    /// <summary>The patient in the route gets access to the record of the patient with the given record number.</summary>
    [HttpPost]
    [Authorize(Roles = DeskRoles)]
    public async Task<ActionResult<ApiResponse<FamilyLinkDto>>> Add(int patientId, [FromBody] AddRequest request, CancellationToken ct) =>
        Ok(ApiResponse<FamilyLinkDto>.Ok(await _mediator.Send(
            new AddFamilyLinkCommand(patientId, request.DependentMedicalRecordNumber ?? "", request.Relationship ?? ""), ct)));

    [HttpDelete("{linkId:int}")]
    [Authorize(Roles = DeskRoles)]
    public async Task<ActionResult<ApiResponse<object>>> Revoke(int patientId, int linkId, CancellationToken ct)
    {
        await _mediator.Send(new RevokeFamilyLinkCommand(linkId, patientId), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
