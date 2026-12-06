using HrmsH.Application.Common.Models;
using MediatR;

namespace HrmsH.Application.Pharmacy.Products.Queries;

public sealed record GetProductsQuery(
    string? Search,
    bool? IsActive,
    int Page = 1,
    int PageSize = 20,
    string? SortBy = "Name",
    bool SortDescending = false) : IRequest<PagedResult<ProductListDto>>;

public sealed class ProductListDto
{
    public int Id { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? GenericName { get; init; }
    public string? Barcode { get; init; }
    public string? Unit { get; init; }
    public decimal? DefaultSalePrice { get; init; }
    public bool IsActive { get; init; }
    public int? ReorderLevel { get; init; }
    /// <summary>Quantity in non-expired batches.</summary>
    public int OnHand { get; init; }
    public bool IsLowStock => ReorderLevel.HasValue && OnHand <= ReorderLevel.Value;
}
