namespace HrmsH.Api.Authorization;

/// <summary>
/// Puts an endpoint under another action of its module than its HTTP method says, e.g. [Permission("approve")] on validating lab results.
/// The value is an action (view, create, edit, delete, approve) or a full key ("billing.approve").
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PermissionAttribute : Attribute
{
    public PermissionAttribute(string value) => Value = value;
    public string Value { get; }
}
