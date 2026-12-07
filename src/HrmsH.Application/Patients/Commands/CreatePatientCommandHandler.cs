using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Patients.Dtos;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Commands;

public sealed class CreatePatientCommandHandler : IRequestHandler<CreatePatientCommand, PatientDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityContextService _facility;

    public CreatePatientCommandHandler(IHrmsDbContext db, ICurrentUserService currentUser, IFacilityContextService facility)
    {
        _db = db;
        _currentUser = currentUser;
        _facility = facility;
    }

    public async Task<PatientDto> Handle(CreatePatientCommand request, CancellationToken cancellationToken)
    {
        var hospitalId = await ResolveHospitalIdAsync(cancellationToken);

        var mrn = request.MedicalRecordNumber.Trim();

        // A deleted record keeps its number, so the query filter is left out here.
        var exists = await _db.Patients.IgnoreQueryFilters().AnyAsync(
            x => x.HospitalId == hospitalId && x.MedicalRecordNumber == mrn,
            cancellationToken);

        if (exists)
            throw new InvalidOperationException("Medical record number already exists.");

        var patient = new Patient
        {
            HospitalId = hospitalId,
            MedicalRecordNumber = mrn,
            FullName = request.FullName.Trim(),
            DateOfBirth = request.DateOfBirth,
            Gender = request.Gender,
            Phone = request.Phone?.Trim(),
            Email = request.Email?.Trim(),
            Address = request.Address,
            BloodGroup = string.IsNullOrWhiteSpace(request.BloodGroup) ? null : PatientValidationRules.NormalizeBloodGroup(request.BloodGroup),
            ChronicConditions = request.ChronicConditions,
            Allergies = request.Allergies,
            ParentGuardianName = request.ParentGuardianName,
            PediatricMtl = request.PediatricMtl,
            PediatricGjtl = request.PediatricGjtl,
            PediatricPkl = request.PediatricPkl,
            PriorLiveBirth = request.PriorLiveBirth,
            PriorAbortion = request.PriorAbortion
        };

        _db.Patients.Add(patient);
        await _db.SaveChangesAsync(cancellationToken);

        return PatientDto.FromEntity(patient);
    }

    /// <summary>
    /// The hospital a new patient belongs to: the user's own hospital; for super admins the hospital of
    /// the selected facility, or the only hospital when there is just one.
    /// </summary>
    private async Task<int> ResolveHospitalIdAsync(CancellationToken ct)
    {
        if (_currentUser.HospitalId is int own)
            return own;

        if (_facility.ActiveFacilityId is int facilityId)
        {
            var fromFacility = await _db.Facilities
                .Where(f => f.Id == facilityId)
                .Select(f => (int?)f.HospitalId)
                .FirstOrDefaultAsync(ct);
            if (fromFacility is int hid)
                return hid;
        }

        var hospitals = await _db.Hospitals.Select(h => h.Id).Take(2).ToListAsync(ct);
        if (hospitals.Count == 1)
            return hospitals[0];

        throw new InvalidOperationException(
            "Select a facility first so the patient is registered in the correct hospital.");
    }
}
