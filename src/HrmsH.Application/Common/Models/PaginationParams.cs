namespace HrmsH.Application.Common.Models;

public sealed class PaginationParams
{
    /// <summary>Upper bound for one page; reference lists (facilities, departments) ask for up to 1000 rows.</summary>
    public const int MaxPageSize = 1000;

    private readonly int _pageNumber = 1;
    private readonly int _pageSize = 20;

    public int PageNumber
    {
        get => _pageNumber;
        init => _pageNumber = Math.Max(1, value);
    }

    public int PageSize
    {
        get => _pageSize;
        init => _pageSize = Math.Clamp(value, 1, MaxPageSize);
    }

    public string? SortBy { get; init; }
    public bool SortDesc { get; init; }

    public string? Search { get; init; }
}
