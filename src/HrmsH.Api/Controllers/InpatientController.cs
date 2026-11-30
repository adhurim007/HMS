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
    public sealed record AdmitRequest(int PatientId, int BedId, int? AttendingDoctorId, string? Reason, string? Diagnosis, string? DiagnosisCode = null);
    public sealed record TransferRequest(int ToBedId, string? Reason);
    public sealed record DischargeRequest(DischargeDisposition Disposition, string? Summary, bool CreateStayInvoice = true,
        string? DischargeDiagnosis = null, string? DischargeDiagnosisCode = null, string? FollowUpInstructions = null);
    public sealed record MedicationOrderRequest(int? ProductId, string DrugName, string Dose, MedicationRoute Route,
        string? ScheduleTimes, bool IsPrn, string? Instructions, DateTime? StartAt, DateTime? EndAt);
    public sealed record StopOrderRequest(string? Reason);
    public sealed record AdministrationRequest(DateTime? ScheduledFor, AdministrationStatus Status, string? Notes);
    public sealed record NoteRequest(NursingNoteCategory Category, string Text);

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
            new AdmitPatientCommand(r.PatientId, r.BedId, r.AttendingDoctorId, r.Reason, r.Diagnosis, r.DiagnosisCode))));

    [HttpPost("admissions/{id:int}/transfer")]
    [Authorize(Roles = Clinical)]
    public async Task<ActionResult<ApiResponse<AdmissionDto>>> Transfer([FromRoute] int id, [FromBody] TransferRequest r)
        => Ok(ApiResponse<AdmissionDto>.Ok(await _mediator.Send(new TransferPatientCommand(id, r.ToBedId, r.Reason))));

    [HttpPost("admissions/{id:int}/discharge")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor")]
    public async Task<ActionResult<ApiResponse<AdmissionDto>>> Discharge([FromRoute] int id, [FromBody] DischargeRequest r)
        => Ok(ApiResponse<AdmissionDto>.Ok(await _mediator.Send(
            new DischargePatientCommand(id, r.Disposition, r.Summary, r.CreateStayInvoice,
                r.DischargeDiagnosis, r.DischargeDiagnosisCode, r.FollowUpInstructions))));

    // ---------------- Admission record ----------------

    [HttpGet("admissions/{id:int}")]
    public async Task<ActionResult<ApiResponse<AdmissionDetailDto>>> Admission([FromRoute] int id)
        => Ok(ApiResponse<AdmissionDetailDto>.Ok(await _mediator.Send(new GetAdmissionDetailQuery(id))));

    /// <summary>Discharge letter (epikriza) as PDF; marked DRAFT while the patient is still admitted.</summary>
    [HttpGet("admissions/{id:int}/discharge-letter")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse,Reception")]
    public async Task<IActionResult> DischargeLetter([FromRoute] int id)
    {
        var pdf = await _mediator.Send(new GetDischargeLetterPdfQuery(id));
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    // ---------------- Medication orders & MAR ----------------

    [HttpGet("admissions/{id:int}/mar")]
    public async Task<ActionResult<ApiResponse<MarDto>>> Mar([FromRoute] int id, [FromQuery] DateTime? date)
        => Ok(ApiResponse<MarDto>.Ok(await _mediator.Send(new GetMarQuery(id, date))));

    [HttpPost("admissions/{id:int}/medication-orders")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Doctor")]
    public async Task<ActionResult<ApiResponse<MedicationOrderDto>>> CreateOrder([FromRoute] int id, [FromBody] MedicationOrderRequest r)
        => Ok(ApiResponse<MedicationOrderDto>.Ok(await _mediator.Send(new CreateMedicationOrderCommand(
            id, r.ProductId, r.DrugName, r.Dose, r.Route, r.ScheduleTimes, r.IsPrn, r.Instructions, r.StartAt, r.EndAt))));

    [HttpPost("medication-orders/{orderId:int}/stop")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Doctor")]
    public async Task<ActionResult<ApiResponse<MedicationOrderDto>>> StopOrder([FromRoute] int orderId, [FromBody] StopOrderRequest r)
        => Ok(ApiResponse<MedicationOrderDto>.Ok(await _mediator.Send(new StopMedicationOrderCommand(orderId, r.Reason))));

    [HttpPost("medication-orders/{orderId:int}/administrations")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Doctor,Nurse")]
    public async Task<ActionResult<ApiResponse<MarSlotDto>>> Administer([FromRoute] int orderId, [FromBody] AdministrationRequest r)
        => Ok(ApiResponse<MarSlotDto>.Ok(await _mediator.Send(new RecordAdministrationCommand(orderId, r.ScheduledFor, r.Status, r.Notes))));

    // ---------------- Nursing notes ----------------

    [HttpGet("admissions/{id:int}/notes")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NursingNoteDto>>>> Notes([FromRoute] int id)
        => Ok(ApiResponse<IReadOnlyList<NursingNoteDto>>.Ok(await _mediator.Send(new GetNursingNotesQuery(id))));

    [HttpPost("admissions/{id:int}/notes")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Doctor,Nurse")]
    public async Task<ActionResult<ApiResponse<NursingNoteDto>>> AddNote([FromRoute] int id, [FromBody] NoteRequest r)
        => Ok(ApiResponse<NursingNoteDto>.Ok(await _mediator.Send(new AddNursingNoteCommand(id, r.Category, r.Text))));
}
