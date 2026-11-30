using HrmsH.Api.Models;
using HrmsH.Application.Inpatient;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Inpatient;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Inpatient care: wards, beds, bed board, admission, transfer and discharge.</summary>
[ApiController]
[Route("api/inpatient")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class InpatientController : ControllerBase
{
    private const string WardAdmins = "SuperAdmin,HospitalAdmin,Manager";
    private const string Clinical = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse,Reception";

    private readonly IMediator _mediator;

    public InpatientController(IMediator mediator) => _mediator = mediator;

    public sealed record WardRequest(string Name, string? Code, string? Floor, int? DepartmentId, decimal DailyRate, bool IsActive = true);
    public sealed record AddBedsRequest(string Prefix, int StartNumber, int Count);
    public sealed record BedStatusRequest(BedStatus Status);
    public sealed record AdmitRequest(int PatientId, int BedId, int? AttendingDoctorId, string? Reason, string? Diagnosis);
    public sealed record TransferRequest(int ToBedId, string? Reason);
    public sealed record DischargeRequest(DischargeDisposition Disposition, string? Summary, bool CreateStayInvoice = true);

    [HttpGet("board")]
    public async Task<ActionResult<ApiResponse<BedBoardDto>>> Board([FromQuery] int? wardId)
        => Ok(ApiResponse<BedBoardDto>.Ok(await _mediator.Send(new GetBedBoardQuery(wardId))));

    [HttpGet("wards")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WardDto>>>> Wards()
        => Ok(ApiResponse<IReadOnlyList<WardDto>>.Ok(await _mediator.Send(new GetWardsQuery())));

    [HttpPost("wards")]
    [Authorize(Roles = WardAdmins)]
    public async Task<ActionResult<ApiResponse<WardDto>>> CreateWard([FromBody] WardRequest r)
        => Ok(ApiResponse<WardDto>.Ok(await _mediator.Send(
            new CreateWardCommand(r.Name, r.Code, r.Floor, r.DepartmentId, r.DailyRate))));

    [HttpPut("wards/{id:int}")]
    [Authorize(Roles = WardAdmins)]
    public async Task<ActionResult<ApiResponse<WardDto>>> UpdateWard([FromRoute] int id, [FromBody] WardRequest r)
        => Ok(ApiResponse<WardDto>.Ok(await _mediator.Send(
            new UpdateWardCommand(id, r.Name, r.Code, r.Floor, r.DepartmentId, r.DailyRate, r.IsActive))));

    [HttpPost("wards/{id:int}/beds")]
    [Authorize(Roles = WardAdmins)]
    public async Task<ActionResult<ApiResponse<int>>> AddBeds([FromRoute] int id, [FromBody] AddBedsRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new AddBedsCommand(id, r.Prefix, r.StartNumber, r.Count))));

    [HttpPut("beds/{id:int}/status")]
    [Authorize(Roles = Clinical)]
    public async Task<ActionResult<ApiResponse<BedStatus>>> SetBedStatus([FromRoute] int id, [FromBody] BedStatusRequest r)
        => Ok(ApiResponse<BedStatus>.Ok(await _mediator.Send(new SetBedStatusCommand(id, r.Status))));

    [HttpGet("admissions")]
    public async Task<ActionResult<PagedApiResponse<AdmissionDto>>> Admissions(
        [FromQuery] AdmissionStatus? status, [FromQuery] int? patientId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _mediator.Send(new GetAdmissionsQuery(status, patientId, page, pageSize));
        return Ok(new PagedApiResponse<AdmissionDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpPost("admissions")]
    [Authorize(Roles = Clinical)]
    public async Task<ActionResult<ApiResponse<AdmissionDto>>> Admit([FromBody] AdmitRequest r)
        => Ok(ApiResponse<AdmissionDto>.Ok(await _mediator.Send(
            new AdmitPatientCommand(r.PatientId, r.BedId, r.AttendingDoctorId, r.Reason, r.Diagnosis))));

    [HttpPost("admissions/{id:int}/transfer")]
    [Authorize(Roles = Clinical)]
    public async Task<ActionResult<ApiResponse<AdmissionDto>>> Transfer([FromRoute] int id, [FromBody] TransferRequest r)
        => Ok(ApiResponse<AdmissionDto>.Ok(await _mediator.Send(new TransferPatientCommand(id, r.ToBedId, r.Reason))));

    [HttpPost("admissions/{id:int}/discharge")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor")]
    public async Task<ActionResult<ApiResponse<AdmissionDto>>> Discharge([FromRoute] int id, [FromBody] DischargeRequest r)
        => Ok(ApiResponse<AdmissionDto>.Ok(await _mediator.Send(
            new DischargePatientCommand(id, r.Disposition, r.Summary, r.CreateStayInvoice))));
}
