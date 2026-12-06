using HrmsH.Api.Models;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Portal;
using HrmsH.Domain.Identity;

namespace HrmsH.Api.Middlewares;

/// <summary>
/// Family access in the patient portal: a signed-in patient may send X-Portal-Patient with the id of a family
/// member linked to them by the reception desk. The link is checked on every request (revoking it ends the access
/// at once); the validated id goes into HttpContext.Items, and CurrentUserService.PatientId returns it, so every
/// portal handler works for that person without knowing about family links.
/// </summary>
public sealed class PortalActingPatientMiddleware
{
    public const string HeaderName = "X-Portal-Patient";
    public const string ItemKey = "HrmsH.ActingPatientId";
    public const string AccountPatientClaim = "patient_id";

    private readonly RequestDelegate _next;

    public PortalActingPatientMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, IHrmsDbContext db)
    {
        var header = context.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(header) || context.User.Identity?.IsAuthenticated != true || !context.User.IsInRole(SystemRoles.Patient)
            || !int.TryParse(context.User.FindFirst(AccountPatientClaim)?.Value, out var account))
        {
            await _next(context);
            return;
        }

        if (!int.TryParse(header, out var requested) || !await PortalFamily.MayActForAsync(db, account, requested, context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail("You do not have access to this family member's record."), context.RequestAborted);
            return;
        }

        if (requested != account) context.Items[ItemKey] = requested;
        await _next(context);
    }
}
