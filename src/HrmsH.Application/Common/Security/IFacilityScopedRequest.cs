namespace HrmsH.Application.Common.Security;

/// <summary>
/// Marks a MediatR request that carries a client-supplied FacilityId.
/// FacilityAccessBehavior verifies the current user may access that facility before the handler runs.
/// </summary>
public interface IFacilityScopedRequest
{
    int? FacilityId { get; }
}
