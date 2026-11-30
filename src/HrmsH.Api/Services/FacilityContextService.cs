using HrmsH.Api.Middlewares;
using HrmsH.Application.Common.Interfaces;

namespace HrmsH.Api.Services;

/// <summary>
/// Exposes the active facility that FacilityContextMiddleware has already validated
/// against the current user's access. Never reads raw headers directly.
/// </summary>
public sealed class FacilityContextService : IFacilityContextService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public FacilityContextService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public int? ActiveFacilityId =>
        _httpContextAccessor.HttpContext?.Items.TryGetValue(FacilityContextMiddleware.ItemKey, out var value) == true
            ? value as int?
            : null;
}
