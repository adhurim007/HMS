using HrmsH.Application.Abstractions;
using HrmsH.Application.Appointments.Dtos;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Models;
using HrmsH.Domain.Appointments;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments.Queries;

public sealed class GetAppointmentsQueryHandler : IRequestHandler<GetAppointmentsQuery, PagedResult<AppointmentDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IFacilityContextService _facilityContext;

    public GetAppointmentsQueryHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentClinician clinician)
    {
        _clinician = clinician;
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<PagedResult<AppointmentDto>> Handle(GetAppointmentsQuery request, CancellationToken cancellationToken)
    {
        var p = request.Pagination;

        // Doctor-only users always see their own diary, whatever doctor filter was sent.
        var doctorFilter = request.DoctorId;
        if (await _clinician.ScopeAsync(cancellationToken) is { } me) doctorFilter = me.StaffMemberId;

        var query = _db.Appointments.AsNoTracking();
        var effectiveFacilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId;
        if (effectiveFacilityId.HasValue)
            query = query.Where(x => x.FacilityId == effectiveFacilityId.Value);

        if (request.PatientId is int patientId)
            query = query.Where(x => x.PatientId == patientId);

        if (doctorFilter is int doctorId)
            query = query.Where(x => x.DoctorId == doctorId);

        if (request.DepartmentId is int depId)
            query = query.Where(x => x.DepartmentId == depId);

        if (request.From is DateTime from)
            query = query.Where(x => x.ScheduledStart >= from);

        if (request.To is DateTime to)
        {
            // A date without a time means the whole of that day.
            var until = to.TimeOfDay == TimeSpan.Zero ? to.AddDays(1) : to.AddTicks(1);
            query = query.Where(x => x.ScheduledStart < until);
        }

        if (request.Status is AppointmentStatus status)
            query = query.Where(x => x.Status == status);

        if (!string.IsNullOrWhiteSpace(p.Search))
        {
            var term = p.Search.Trim();
            query = query.Where(x => (x.Reason != null && x.Reason.Contains(term)) ||
                _db.Patients.Any(pt => pt.Id == x.PatientId &&
                    (pt.FullName.Contains(term) || pt.MedicalRecordNumber.Contains(term) || (pt.Phone != null && pt.Phone.Contains(term)))));
        }

        query = (p.SortBy?.ToLowerInvariant()) switch
        {
            "date" or "scheduledstart" => p.SortDesc ? query.OrderByDescending(x => x.ScheduledStart) : query.OrderBy(x => x.ScheduledStart),
            _ => query.OrderByDescending(x => x.Id)
        };

        var total = await query.CountAsync(cancellationToken);

        var items = await AppointmentDto.Project(_db, query.Skip((p.PageNumber - 1) * p.PageSize).Take(p.PageSize)).ToListAsync(cancellationToken);

        return new PagedResult<AppointmentDto>
        {
            Items = items,
            TotalCount = total
        };
    }
}

