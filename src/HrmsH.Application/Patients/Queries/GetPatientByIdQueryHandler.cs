using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Patients.Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Queries;

/// <summary>Patient details.</summary>
/// <remarks>
/// Deliberately NOT limited to the doctor's own patients (hospital decision, 2026-12-01): colleagues need each
/// other's records for continuity of care. Lists are limited (ICurrentClinician); opening a record by id is not.
/// The hospital filter still applies, so records of other hospitals stay invisible.
/// </remarks>
public sealed class GetPatientByIdQueryHandler : IRequestHandler<GetPatientByIdQuery, PatientDto>
{
    private readonly IHrmsDbContext _db;

    public GetPatientByIdQueryHandler(IHrmsDbContext db)
    {
        _db = db;
    }

    public async Task<PatientDto> Handle(GetPatientByIdQuery request, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (patient is null)
            throw new NotFoundException("Patient not found.");

        return PatientDto.FromEntity(patient);
    }
}
