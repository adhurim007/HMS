using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Patients.Visits.Dtos;
using HrmsH.Domain.Patients;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Visits.Commands;

public sealed class UpdateVisitCommandHandler : IRequestHandler<UpdateVisitCommand, VisitDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IFacilityContextService _facilityContext;

    public UpdateVisitCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentClinician clinician)
    {
        _clinician = clinician;
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<VisitDto> Handle(UpdateVisitCommand request, CancellationToken cancellationToken)
    {
        var entity = await _db.Visits.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (entity is null)
            throw new NotFoundException("Visit not found.");

        await _clinician.EnsureOwnsAsync(entity.DoctorId, "visit", cancellationToken);
        if (await _clinician.ScopeAsync(cancellationToken) is { } me)
            request = request with { DoctorId = me.StaffMemberId };

        if (entity.Status == VisitStatus.Completed)
            throw new InvalidOperationException(Tr.T("The visit is finished. Reopen it to make changes."));

        var facilityId = request.FacilityId ?? entity.FacilityId ?? _facilityContext.ActiveFacilityId;
        if (request.DoctorId.HasValue && facilityId.HasValue && (request.DoctorId != entity.DoctorId || (entity.FacilityId.HasValue && facilityId != entity.FacilityId)))
        {
            var assignedToFacility = await _db.StaffFacilityAssignments
                .AsNoTracking()
                .AnyAsync(x => x.StaffMemberId == request.DoctorId.Value && x.FacilityId == facilityId.Value, cancellationToken);
            if (!assignedToFacility)
                throw new InvalidOperationException("Doctor is not assigned to the selected facility.");
        }

        entity.FacilityId = facilityId;
        if (request.DoctorId.HasValue) entity.DoctorId = request.DoctorId;
        if (request.VisitDate.HasValue) entity.VisitDate = request.VisitDate.Value;
        entity.ChiefComplaint = request.ChiefComplaint;
        entity.Notes = request.Notes;
        entity.Diagnosis = request.Diagnosis;
        entity.DiagnosisCode = await HrmsH.Application.Clinical.Icd10.ValidateAsync(_db, request.DiagnosisCode, cancellationToken);

        if (entity.VisitFormTemplate == VisitFormTemplates.General)
            entity.ClinicalDataJson = null;
        else if (request.ClinicalDataJson is not null)
            entity.ClinicalDataJson = VisitClinicalJsonGuard.NormalizeOrThrow(request.ClinicalDataJson, entity.VisitFormTemplate);

        await _db.SaveChangesAsync(cancellationToken);

        // No list = services untouched (autosave of the notes only).
        if (request.Services is not null)
            await VisitServiceRules.ApplyAsync(_db, entity.Id, request.Services, cancellationToken);

        var persisted = await _db.Visits.AsNoTracking()
            .FirstAsync(x => x.Id == entity.Id, cancellationToken);
        return await VisitDtoFactory.FromEntityAsync(_db, persisted, cancellationToken);
    }
}
