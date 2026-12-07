using HrmsH.Application.Abstractions;
using HrmsH.Application.Appointments.Dtos;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Appointments;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments.Commands;

public sealed class CreateAppointmentCommandHandler : IRequestHandler<CreateAppointmentCommand, AppointmentDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;
    private readonly IFacilityContextService _facilityContext;

    public CreateAppointmentCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentClinician clinician, IDateTime clock)
    {
        _clinician = clinician;
        _clock = clock;
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<AppointmentDto> Handle(CreateAppointmentCommand request, CancellationToken cancellationToken)
    {
        // A doctor-only user books into their own diary and department.
        if (await _clinician.ScopeAsync(cancellationToken) is { } me)
            request = request with { DoctorId = me.StaffMemberId, DepartmentId = me.DepartmentId };

        var patientExists = await _db.Patients
            .AnyAsync(x => x.Id == request.PatientId, cancellationToken);

        if (!patientExists)
            throw new NotFoundException("Patient not found.");

        AppointmentRules.EnsureNotPast(request.ScheduledStart, _clock);
        var facilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId;
        var end = await AppointmentRules.CheckAsync(_db, null, request.PatientId, request.DoctorId, facilityId, request.ServiceItemId,
            request.ScheduledStart, request.ScheduledEnd, cancellationToken);

        AppointmentWaitlistEntry? waiting = null;
        if (request.WaitlistEntryId is int wid)
            waiting = await _db.AppointmentWaitlist.FirstOrDefaultAsync(w => w.Id == wid && w.PatientId == request.PatientId, cancellationToken)
                ?? throw new NotFoundException(Tr.T("Waiting list entry not found."));

        var entity = new Appointment
        {
            FacilityId = facilityId,
            PatientId = request.PatientId,
            DoctorId = request.DoctorId,
            DepartmentId = request.DepartmentId,
            ScheduledStart = request.ScheduledStart,
            ScheduledEnd = end,
            Status = AppointmentStatus.Pending,
            Reason = request.Reason,
            ServiceItemId = request.ServiceItemId
        };

        _db.Appointments.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        if (waiting is not null)
        {
            waiting.Status = WaitlistStatus.Booked;
            waiting.AppointmentId = entity.Id;
            await _db.SaveChangesAsync(cancellationToken);
        }
        await AppointmentNotices.BookedAsync(_db, entity, cancellationToken);

        return await AppointmentDto.Project(_db, _db.Appointments.AsNoTracking().Where(x => x.Id == entity.Id)).SingleAsync(cancellationToken);
    }
}
