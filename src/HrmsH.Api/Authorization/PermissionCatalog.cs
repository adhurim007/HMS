using HrmsH.Application.Administration.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;

namespace HrmsH.Api.Authorization;

/// <summary>Built once from the controllers: which permission every endpoint is, and which roles the code lets in.</summary>
public sealed class PermissionCatalog : IPermissionCatalog
{
    private readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>>> _endpoints;

    public PermissionCatalog(IActionDescriptorCollectionProvider actions)
    {
        _endpoints = new Lazy<IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>>>(() =>
            actions.ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
                .Where(a => !a.EndpointMetadata.OfType<IAllowAnonymous>().Any())
                .Select(a => (Key: KeyFor(a, a.EndpointMetadata.OfType<IHttpMethodMetadata>().FirstOrDefault()?.HttpMethods.FirstOrDefault() ?? "GET"), Roles: RolesInCode(a)))
                .Where(x => x.Key != null)
                .GroupBy(x => x.Key!)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<IReadOnlySet<string>>)g.Select(x => x.Roles).ToList()));
    }

    public IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>> Endpoints => _endpoints.Value;

    public DefaultAccess DefaultFor(string role, string permission)
    {
        if (!Endpoints.TryGetValue(permission, out var list) || list.Count == 0) return DefaultAccess.None;
        var allowed = list.Count(roles => roles.Count == 0 || roles.Any(r => PermissionMatrix.Normalize(r) == role));
        return allowed == 0 ? DefaultAccess.None : allowed == list.Count ? DefaultAccess.Full : DefaultAccess.Partial;
    }

    /// <summary>"module.action" of an endpoint, or null when its controller is not in the matrix.</summary>
    public static string? KeyFor(ControllerActionDescriptor action, string httpMethod)
    {
        if (!PermissionMatrix.ModuleOfController.TryGetValue(action.ControllerName, out var module)) return null;
        var explicitValue = action.MethodInfo.GetCustomAttributes(typeof(PermissionAttribute), true).OfType<PermissionAttribute>().FirstOrDefault()?.Value;
        if (explicitValue is not null)
            return explicitValue.Contains('.') ? explicitValue : $"{module}.{explicitValue.ToLowerInvariant()}";
        return PermissionMatrix.Key(module, PermissionMatrix.ActionOf(httpMethod));
    }

    /// <summary>Roles every [Authorize(Roles=…)] on the controller and the action allow (all of them must pass); empty = any signed-in user.</summary>
    private static IReadOnlySet<string> RolesInCode(ControllerActionDescriptor action)
    {
        HashSet<string>? set = null;
        foreach (var data in action.EndpointMetadata.OfType<IAuthorizeData>().Where(d => !string.IsNullOrWhiteSpace(d.Roles)))
        {
            var roles = data.Roles!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (set is null) set = roles;
            else set.IntersectWith(roles);
        }
        return set ?? new HashSet<string>();
    }
}
