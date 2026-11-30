using HrmsH.Api.Models;
using HrmsH.Application.Insurance;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Insurance;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Health insurance: insurers & plans, patient policies, invoice coverage and the claims cycle.</summary>
[ApiController]
[Route("api/insurance")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class InsuranceController : ControllerBase
{
    private const string Admins = "SuperAdmin,HospitalAdmin,Manager";
    private const string Billing = "SuperAdmin,HospitalAdmin,Manager,Finance,Reception";
    private const string FinanceOnly = "SuperAdmin,HospitalAdmin,Manager,Finance";

    private readonly IMediator _mediator;

    public InsuranceController(IMediator mediator) => _mediator = mediator;

    public sealed record InsurerRequest(string Name, string? Code, string? Phone, string? Email, int PaymentTermsDays = 30, bool IsActive = true);
    public sealed record PlanRequest(string Name, decimal ServicesCoveragePercent, decimal LaboratoryCoveragePercent, decimal PharmacyCoveragePercent,
        decimal CopayPerInvoice, decimal? AnnualLimit, bool IsActive = true);
    public sealed record PolicyRequest(int InsurancePlanId, string PolicyNumber, string? HolderName, DateTime ValidFrom, DateTime? ValidTo,
        bool IsPrimary = true, bool IsActive = true);
    public sealed record ApplyRequest(int? PatientInsuranceId);
    public sealed record SubmitRequest(IReadOnlyList<int> ClaimIds);
    public sealed record DecisionRequest(decimal ApprovedAmount, string? Note);
    public sealed record ClaimPaymentRequest(decimal Amount, string? Reference, DateTime? PaymentDate);
    public sealed record RemittanceRequest(int InsurerId, decimal TotalAmount, string Reference, DateTime? PaymentDate,
        IReadOnlyList<RemittanceAllocation>? Allocations);

    // ---------- Insurers & plans ----------

    [HttpGet("insurers")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InsurerDto>>>> Insurers([FromQuery] bool includeInactive = false)
        => Ok(ApiResponse<IReadOnlyList<InsurerDto>>.Ok(await _mediator.Send(new GetInsurersQuery(includeInactive))));

    [HttpPost("insurers")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<int>>> CreateInsurer([FromBody] InsurerRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SaveInsurerCommand(null, r.Name, r.Code, r.Phone, r.Email, r.PaymentTermsDays, r.IsActive))));

    [HttpPut("insurers/{id:int}")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<int>>> UpdateInsurer([FromRoute] int id, [FromBody] InsurerRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SaveInsurerCommand(id, r.Name, r.Code, r.Phone, r.Email, r.PaymentTermsDays, r.IsActive))));

    [HttpPost("insurers/{insurerId:int}/plans")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<InsurancePlanDto>>> CreatePlan([FromRoute] int insurerId, [FromBody] PlanRequest r)
        => Ok(ApiResponse<InsurancePlanDto>.Ok(await _mediator.Send(new SavePlanCommand(null, insurerId, r.Name, r.ServicesCoveragePercent,
            r.LaboratoryCoveragePercent, r.PharmacyCoveragePercent, r.CopayPerInvoice, r.AnnualLimit, r.IsActive))));

    [HttpPut("insurers/{insurerId:int}/plans/{id:int}")]
    [Authorize(Roles = Admins)]
    public async Task<ActionResult<ApiResponse<InsurancePlanDto>>> UpdatePlan([FromRoute] int insurerId, [FromRoute] int id, [FromBody] PlanRequest r)
        => Ok(ApiResponse<InsurancePlanDto>.Ok(await _mediator.Send(new SavePlanCommand(id, insurerId, r.Name, r.ServicesCoveragePercent,
            r.LaboratoryCoveragePercent, r.PharmacyCoveragePercent, r.CopayPerInvoice, r.AnnualLimit, r.IsActive))));

    // ---------- Patient policies ----------

    [HttpGet("patients/{patientId:int}/policies")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PatientInsuranceDto>>>> Policies([FromRoute] int patientId)
        => Ok(ApiResponse<IReadOnlyList<PatientInsuranceDto>>.Ok(await _mediator.Send(new GetPatientInsurancesQuery(patientId))));

    [HttpPost("patients/{patientId:int}/policies")]
    [Authorize(Roles = Billing)]
    public async Task<ActionResult<ApiResponse<int>>> AddPolicy([FromRoute] int patientId, [FromBody] PolicyRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SavePatientInsuranceCommand(null, patientId, r.InsurancePlanId, r.PolicyNumber,
            r.HolderName, r.ValidFrom, r.ValidTo, r.IsPrimary, r.IsActive))));

    [HttpPut("patients/{patientId:int}/policies/{id:int}")]
    [Authorize(Roles = Billing)]
    public async Task<ActionResult<ApiResponse<int>>> UpdatePolicy([FromRoute] int patientId, [FromRoute] int id, [FromBody] PolicyRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SavePatientInsuranceCommand(id, patientId, r.InsurancePlanId, r.PolicyNumber,
            r.HolderName, r.ValidFrom, r.ValidTo, r.IsPrimary, r.IsActive))));

    // ---------- Invoice coverage ----------

    [HttpGet("invoices/{invoiceId:int}")]
    [Authorize(Roles = Billing)]
    public async Task<ActionResult<ApiResponse<InvoiceInsuranceDto>>> InvoiceCoverage([FromRoute] int invoiceId)
        => Ok(ApiResponse<InvoiceInsuranceDto>.Ok(await _mediator.Send(new GetInvoiceInsuranceQuery(invoiceId))));

    [HttpPost("invoices/{invoiceId:int}/apply")]
    [Authorize(Roles = Billing)]
    public async Task<ActionResult<ApiResponse<InvoiceInsuranceDto>>> Apply([FromRoute] int invoiceId, [FromBody] ApplyRequest r)
        => Ok(ApiResponse<InvoiceInsuranceDto>.Ok(await _mediator.Send(new ApplyInsuranceCommand(invoiceId, r.PatientInsuranceId))));

    // ---------- Claims ----------

    [HttpGet("claims")]
    [Authorize(Roles = FinanceOnly + ",Reception")]
    public async Task<ActionResult<PagedApiResponse<ClaimDto>>> Claims([FromQuery] ClaimStatus? status, [FromQuery] int? insurerId,
        [FromQuery] bool overdueOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
    {
        var result = await _mediator.Send(new GetClaimsQuery(status, insurerId, overdueOnly, page, pageSize));
        return Ok(new PagedApiResponse<ClaimDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("claims/export")]
    [Authorize(Roles = FinanceOnly)]
    public async Task<IActionResult> Export([FromQuery] int? insurerId, [FromQuery] ClaimStatus? status)
    {
        var (name, content) = await _mediator.Send(new ExportClaimsQuery(insurerId, status));
        return File(content, "text/csv", name);
    }

    [HttpPost("claims/submit")]
    [Authorize(Roles = FinanceOnly)]
    public async Task<ActionResult<ApiResponse<int>>> Submit([FromBody] SubmitRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SubmitClaimsCommand(r.ClaimIds))));

    [HttpPost("claims/{id:int}/decision")]
    [Authorize(Roles = FinanceOnly)]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> Decide([FromRoute] int id, [FromBody] DecisionRequest r)
        => Ok(ApiResponse<ClaimDto>.Ok(await _mediator.Send(new DecideClaimCommand(id, r.ApprovedAmount, r.Note))));

    [HttpPost("claims/{id:int}/payments")]
    [Authorize(Roles = FinanceOnly)]
    public async Task<ActionResult<ApiResponse<ClaimDto>>> Pay([FromRoute] int id, [FromBody] ClaimPaymentRequest r)
        => Ok(ApiResponse<ClaimDto>.Ok(await _mediator.Send(new RecordClaimPaymentCommand(id, r.Amount, r.Reference, r.PaymentDate))));

    /// <summary>One transfer from an insurer spread over several approved claims (oldest first unless allocated).</summary>
    [HttpPost("remittances")]
    [Authorize(Roles = FinanceOnly)]
    public async Task<ActionResult<ApiResponse<RemittanceResult>>> Remittance([FromBody] RemittanceRequest r)
        => Ok(ApiResponse<RemittanceResult>.Ok(await _mediator.Send(new RecordRemittanceCommand(
            r.InsurerId, r.TotalAmount, r.Reference, r.PaymentDate, r.Allocations))));
}
