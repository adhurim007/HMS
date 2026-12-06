using HrmsH.Api.Models;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Organization.Hospitals;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace HrmsH.Api.Middlewares;

/// <summary>Refuses changes in modules the super administrator switched off for the user's hospital (reading stays possible).</summary>
public sealed class HospitalModuleMiddleware
{
    private readonly RequestDelegate _next;
    public HospitalModuleMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ICurrentUserService user, IHospitalModuleStore store)
    {
        if (context.User.Identity?.IsAuthenticated == true && !user.IsSuperAdmin && user.HospitalId is int hospitalId
            && context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is { } action
            && HospitalModules.ModuleOfChange(action.ControllerName, action.ActionName, context.Request.Method) is { } module
            && (await store.GetDisabledAsync(hospitalId, context.RequestAborted)).Contains(module))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(Tr.T("This module is not active for your hospital.")), context.RequestAborted);
            return;
        }
        await _next(context);
    }
}
