using HrmsH.Api.Models;
using HrmsH.Application.Pharmacy.Products;
using HrmsH.Application.Pharmacy.Products.Commands;
using HrmsH.Application.Pharmacy.Products.Dtos;
using HrmsH.Application.Pharmacy.Products.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Finance,Pharmacist,Manager,Doctor")]
public sealed class ProductsController : ControllerBase
{
    private readonly IMediator _mediator;

    public ProductsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<ProductListDto>>> GetList(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDescending = false,
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null)
    {
        var result = await _mediator.Send(new GetProductsQuery(search, isActive, page, pageSize, sortBy, sortDescending));
        return Ok(new PagedApiResponse<ProductListDto>
        {
            Success = true,
            Items = result.Items,
            TotalCount = result.TotalCount
        });
    }

    /// <summary>The product of a scanned barcode (or a typed product code), with its stock in the active facility.</summary>
    [HttpGet("scan")]
    public async Task<ActionResult<ApiResponse<ScannedProductDto>>> Scan([FromQuery] string code, CancellationToken ct) =>
        Ok(ApiResponse<ScannedProductDto>.Ok(await _mediator.Send(new FindProductByCodeQuery(code), ct)));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<ProductDto>>> GetById([FromRoute] int id)
    {
        var dto = await _mediator.Send(new GetProductByIdQuery(id));
        if (dto is null)
            return NotFound(ApiResponse<ProductDto>.Fail("Product not found."));
        return Ok(ApiResponse<ProductDto>.Ok(dto));
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Pharmacist,Finance")] // medicines and prices: not reception or doctors
    public async Task<ActionResult<ApiResponse<ProductDto>>> Create([FromBody] CreateProductCommand command)
    {
        var dto = await _mediator.Send(command);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, ApiResponse<ProductDto>.Ok(dto));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Pharmacist,Finance")] // medicines and prices: not reception or doctors
    public async Task<ActionResult<ApiResponse<ProductDto>>> Update([FromRoute] int id, [FromBody] UpdateProductCommand command)
    {
        if (id != command.Id)
            return BadRequest(ApiResponse<ProductDto>.Fail("Route id does not match body id."));
        var dto = await _mediator.Send(command);
        return Ok(ApiResponse<ProductDto>.Ok(dto));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Pharmacist,Finance")] // medicines and prices: not reception or doctors
    public async Task<ActionResult<ApiResponse<object>>> Delete([FromRoute] int id)
    {
        await _mediator.Send(new DeleteProductCommand(id));
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
