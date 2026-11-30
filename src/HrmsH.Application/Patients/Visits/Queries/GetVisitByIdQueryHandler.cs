using HrmsH.Application.Abstractions;
using HrmsH.Application.Patients.Visits.Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Visits.Queries;

/// <summary>Visit details.</summary>
/// <remarks>
/// Deliberately NOT limited to the doctor's own patients (hospital decision, 2026-12-01): colleagues need each
/// other's records for continuity of care. Lists are limited (ICurrentClinician); opening a record by id is not.
/// The hospital filter still applies, so records of other hospitals stay invisible.
/// </remarks>
public sealed class GetVisitByIdQueryHandler : IRequestHandler<GetVisitByIdQuery, VisitDto?>
{
    private readonly IHrmsDbContext _db;

    public GetVisitByIdQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<VisitDto?> Handle(GetVisitByIdQuery request, CancellationToken cancellationToken)
    {
        var entity = await _db.Visits
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        return entity is null
            ? null
            : await VisitDtoFactory.FromEntityAsync(_db, entity, cancellationToken);
    }
}
