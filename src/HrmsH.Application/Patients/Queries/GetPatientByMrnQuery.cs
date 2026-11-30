using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Patients.Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Queries;

/// <summary>Exact lookup by medical record number (hospital-scoped like every patient query).</summary>
public sealed record GetPatientByMrnQuery(string MedicalRecordNumber) : IRequest<PatientDto>;

public sealed class GetPatientByMrnQueryHandler : IRequestHandler<GetPatientByMrnQuery, PatientDto>
{
    private readonly IHrmsDbContext _db;

    public GetPatientByMrnQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<PatientDto> Handle(GetPatientByMrnQuery request, CancellationToken cancellationToken)
    {
        var mrn = (request.MedicalRecordNumber ?? string.Empty).Trim();
        if (mrn.Length == 0) throw new InvalidOperationException("Medical record number is required.");

        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.MedicalRecordNumber == mrn, cancellationToken)
                      ?? throw new NotFoundException("Patient not found.");
        return PatientDto.FromEntity(patient);
    }
}
