using System.Security.Claims;
using HrmsH.Application.Administration.Permissions;
using HrmsH.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace HrmsH.Api.Authorization;

/// <summary>
/// Applies the administrator's permission matrix to every [Authorize(Roles = …)] check. Without overrides for the hospital it does nothing,
/// so the roles written in code decide. With overrides, an allowed role gets in even if the code does not list it, and a denied role is
/// kept out even if it does. The super administrator is never restricted.
/// </summary>
public sealed class PermissionMatrixAuthorizationHandler : AuthorizationHandler<RolesAuthorizationRequirement>
{
    private readonly IPermissionOverrideStore _store;

    public PermissionMatrixAuthorizationHandler(IPermissionOverrideStore store) => _store = store;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, RolesAuthorizationRequirement requirement)
    {
        if (context.Resource is not HttpContext http) return;
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true || user.IsInRole(SystemRoles.SuperAdmin)) return;
        if (!int.TryParse(user.FindFirst("hospital_id")?.Value ?? user.FindFirst("HospitalId")?.Value, out var hospitalId)) return;

        var action = http.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (action is null) return;
        var key = PermissionCatalog.KeyFor(action, http.Request.Method);
        if (key is null) return;

        var overrides = await _store.GetAsync(hospitalId, http.RequestAborted);
        if (overrides.Count == 0) return;

        var roles = user.Claims.Where(c => c.Type == ClaimTypes.Role || c.Type == "role").Select(c => c.Value).ToList();
        if (PermissionMatrix.Decide(roles, requirement.AllowedRoles.ToList(), overrides, key)) context.Succeed(requirement);
        else context.Fail();
    }
}
