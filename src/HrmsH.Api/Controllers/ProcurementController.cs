using HrmsH.Api.Models;
using HrmsH.Application.Pharmacy.Procurement;
using HrmsH.Domain.Pharmacy;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Pharmacy procurement: suppliers, reorder suggestions, purchase orders and goods receipt.</summary>
[ApiController]
[Route("api/procurement")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Pharmacist,Finance")]
public sealed class ProcurementController : ControllerBase
{
    private const string Buyers = "SuperAdmin,HospitalAdmin,Manager,Pharmacist";

    private readonly IMediator _mediator;

    public ProcurementController(IMediator mediator) => _mediator = mediator;

    public sealed record SupplierRequest(string Name, string? Code, string? ContactPerson, string? Phone, string? Email,
        string? Address, int LeadTimeDays = 3, bool IsActive = true);
    public sealed record OrderRequest(int SupplierId, DateTime? ExpectedAt, string? Notes, IReadOnlyList<PurchaseOrderLineInput> Lines);
    public sealed record ActionRequest(PurchaseOrderAction Action);
    public sealed record ReceiveRequest(string? SupplierInvoiceReference, decimal PaidAmount, IReadOnlyList<ReceiveLineInput> Lines);

    [HttpGet("suppliers")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SupplierDto>>>> Suppliers([FromQuery] bool includeInactive = false)
        => Ok(ApiResponse<IReadOnlyList<SupplierDto>>.Ok(await _mediator.Send(new GetSuppliersQuery(includeInactive))));

    [HttpPost("suppliers")]
    [Authorize(Roles = Buyers)]
    public async Task<ActionResult<ApiResponse<int>>> CreateSupplier([FromBody] SupplierRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SaveSupplierCommand(null, r.Name, r.Code, r.ContactPerson, r.Phone, r.Email, r.Address, r.LeadTimeDays, r.IsActive))));

    [HttpPut("suppliers/{id:int}")]
    [Authorize(Roles = Buyers)]
    public async Task<ActionResult<ApiResponse<int>>> UpdateSupplier([FromRoute] int id, [FromBody] SupplierRequest r)
        => Ok(ApiResponse<int>.Ok(await _mediator.Send(new SaveSupplierCommand(id, r.Name, r.Code, r.ContactPerson, r.Phone, r.Email, r.Address, r.LeadTimeDays, r.IsActive))));

    [HttpGet("reorder-suggestions")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ReorderSuggestionDto>>>> Suggestions()
        => Ok(ApiResponse<IReadOnlyList<ReorderSuggestionDto>>.Ok(await _mediator.Send(new GetReorderSuggestionsQuery())));

    [HttpGet("orders")]
    public async Task<ActionResult<PagedApiResponse<PurchaseOrderDto>>> Orders([FromQuery] PurchaseOrderStatus? status, [FromQuery] int? supplierId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25)
    {
        var result = await _mediator.Send(new GetPurchaseOrdersQuery(status, supplierId, page, pageSize));
        return Ok(new PagedApiResponse<PurchaseOrderDto> { Success = true, Items = result.Items, TotalCount = result.TotalCount });
    }

    [HttpGet("orders/{id:int}")]
    public async Task<ActionResult<ApiResponse<PurchaseOrderDto>>> Order([FromRoute] int id)
        => Ok(ApiResponse<PurchaseOrderDto>.Ok(await _mediator.Send(new GetPurchaseOrderQuery(id))));

    [HttpGet("orders/{id:int}/pdf")]
    public async Task<IActionResult> OrderPdf([FromRoute] int id)
    {
        var pdf = await _mediator.Send(new GetPurchaseOrderPdfQuery(id));
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpPost("orders")]
    [Authorize(Roles = Buyers)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderDto>>> CreateOrder([FromBody] OrderRequest r)
        => Ok(ApiResponse<PurchaseOrderDto>.Ok(await _mediator.Send(new CreatePurchaseOrderCommand(r.SupplierId, r.ExpectedAt, r.Notes, r.Lines))));

    [HttpPost("orders/{id:int}/action")]
    [Authorize(Roles = Buyers)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderDto>>> Act([FromRoute] int id, [FromBody] ActionRequest r)
        => Ok(ApiResponse<PurchaseOrderDto>.Ok(await _mediator.Send(new ChangePurchaseOrderCommand(id, r.Action))));

    [HttpPost("orders/{id:int}/receive")]
    [Authorize(Roles = Buyers)]
    public async Task<ActionResult<ApiResponse<PurchaseOrderDto>>> Receive([FromRoute] int id, [FromBody] ReceiveRequest r)
        => Ok(ApiResponse<PurchaseOrderDto>.Ok(await _mediator.Send(new ReceivePurchaseOrderCommand(id, r.SupplierInvoiceReference, r.PaidAmount, r.Lines))));
}
