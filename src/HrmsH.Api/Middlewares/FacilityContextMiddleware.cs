using HrmsH.Api.Models;
using HrmsH.Application.Common.Interfaces;

namespace HrmsH.Api.Middlewares;

/// <summary>
/// Resolves the active facility for the request (X-Facility-Id header or ?facilityId=),
/// verifies that the authenticated user may work in it, and stores the validated value in
/// HttpContext.Items for FacilityContextService. Requests for a facility the user cannot
/// access are rejected with 403.
/// </summary>
public sealed class FacilityContextMiddleware
{
    public const string ItemKey = "HrmsH.ActiveFacilityId";

    private readonly RequestDelegate _next;

    public FacilityContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IFacilityAccessService facilityAccess)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        var ct = context.RequestAborted;
        var requested = ReadRequestedFacilityId(context.Request);

        if (requested is int facilityId)
        {
            if (!await facilityAccess.CanAccessFacilityAsync(facilityId, ct))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(
                    ApiResponse<object>.Fail("You do not have access to the selected facility."), ct);
                return;
            }

            context.Items[ItemKey] = facilityId;
        }
        else
        {
            context.Items[ItemKey] = await facilityAccess.GetDefaultFacilityIdAsync(ct);
        }

        await _next(context);
    }

    private static int? ReadRequestedFacilityId(HttpRequest request)
    {
        if (request.Headers.TryGetValue("X-Facility-Id", out var headerValues) &&
            int.TryParse(headerValues.FirstOrDefault(), out var headerId) && headerId > 0)
        {
            return headerId;
        }

        if (request.Query.TryGetValue("facilityId", out var queryValues) &&
            int.TryParse(queryValues.FirstOrDefault(), out var queryId) && queryId > 0)
        {
            return queryId;
        }

        return null;
    }
}
