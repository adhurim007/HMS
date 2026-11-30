using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Security;
using MediatR;

namespace HrmsH.Application.Common.Behaviors;

public sealed class FacilityAccessBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IFacilityAccessService _facilityAccess;

    public FacilityAccessBehavior(IFacilityAccessService facilityAccess)
    {
        _facilityAccess = facilityAccess;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is IFacilityScopedRequest { FacilityId: int facilityId } &&
            !await _facilityAccess.CanAccessFacilityAsync(facilityId, cancellationToken))
        {
            throw new ForbiddenAccessException("You do not have access to the selected facility.");
        }

        return await next();
    }
}
