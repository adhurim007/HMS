using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Visits.Queries;

public sealed class GetVisitsQueryHandler : IRequestHandler<GetVisitsQuery, PagedResult<VisitListDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IFacilityContextService _facilityContext;

    public GetVisitsQueryHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentClinician clinician)
    {
        _clinician = clinician;
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<PagedResult<VisitListDto>> Handle(GetVisitsQuery request, CancellationToken cancellationToken)
    {
        var doctorFilter = request.DoctorId;
        if (await _clinician.ScopeAsync(cancellationToken) is { } me) doctorFilter = me.StaffMemberId;

        var query = _db.Visits.AsNoTracking();
        var effectiveFacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId;
        if (effectiveFacilityId.HasValue)
            query = query.Where(x => x.FacilityId == effectiveFacilityId.Value);

        if (request.PatientId.HasValue)
            query = query.Where(x => x.PatientId == request.PatientId.Value);
        if (doctorFilter is int doctorId)
            query = query.Where(x => x.DoctorId == doctorId);
        if (request.From.HasValue)
            query = query.Where(x => x.VisitDate >= request.From.Value);
        if (request.To.HasValue)
            query = query.Where(x => x.VisitDate <= request.To.Value);

        query = (request.SortBy?.ToLowerInvariant()) switch
        {
            "patientid" => request.SortDescending ? query.OrderByDescending(x => x.PatientId) : query.OrderBy(x => x.PatientId),
            "doctorid" => request.SortDescending ? query.OrderByDescending(x => x.DoctorId) : query.OrderBy(x => x.DoctorId),
            _ => request.SortDescending ? query.OrderByDescending(x => x.VisitDate) : query.OrderBy(x => x.VisitDate)
        };

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new VisitListDto
            {
                Id = x.Id,
                FacilityId = x.FacilityId,
                PatientId = x.PatientId,
                DoctorId = x.DoctorId,
                HasPrescription = _db.Prescriptions.Any(p => p.VisitId == x.Id),
                VisitDate = x.VisitDate,
                VisitFormTemplate = x.VisitFormTemplate,
                ChiefComplaint = x.ChiefComplaint,
                Diagnosis = x.Diagnosis
            })
            .ToListAsync(cancellationToken);

        return new PagedResult<VisitListDto> { Items = items, TotalCount = total };
    }
}
