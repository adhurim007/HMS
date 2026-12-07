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

public sealed class UpdateAppointmentCommandHandler : IRequestHandler<UpdateAppointmentCommand, AppointmentDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;
    private readonly IFacilityContextService _facilityContext;

    public UpdateAppointmentCommandHandler(IHrmsDbContext db, IFacilityContextService facilityContext, ICurrentClinician clinician, IDateTime clock)
    {
        _clinician = clinician;
        _clock = clock;
        _db = db;
        _facilityContext = facilityContext;
    }

    public async Task<AppointmentDto> Handle(UpdateAppointmentCommand request, CancellationToken cancellationToken)
    {
        var entity = await _db.Appointments
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (entity is null)
            throw new NotFoundException("Appointment not found.");

        await _clinician.EnsureOwnsAsync(entity.DoctorId, "appointment", cancellationToken);
        if (await _clinician.ScopeAsync(cancellationToken) is { } me)
            request = request with { DoctorId = me.StaffMemberId, DepartmentId = me.DepartmentId };
        if (entity.Status is AppointmentStatus.Completed or AppointmentStatus.Cancelled)
            throw new InvalidOperationException(Tr.T("A completed or cancelled appointment can no longer be changed."));

        var facilityId = request.FacilityId ?? _facilityContext.ActiveFacilityId ?? entity.FacilityId;
        var moved = entity.ScheduledStart != request.ScheduledStart || entity.DoctorId != request.DoctorId;
        if (entity.ScheduledStart != request.ScheduledStart)
            AppointmentRules.EnsureNotPast(request.ScheduledStart, _clock);
        var end = await AppointmentRules.CheckAsync(_db, entity.Id, entity.PatientId, request.DoctorId, facilityId, request.ServiceItemId,
            request.ScheduledStart, request.ScheduledEnd, cancellationToken);

        entity.FacilityId = facilityId;
        entity.DoctorId = request.DoctorId;
        entity.DepartmentId = request.DepartmentId;
        entity.ServiceItemId = request.ServiceItemId;
        entity.ScheduledStart = request.ScheduledStart;
        entity.ScheduledEnd = end;
        entity.Reason = request.Reason;

        await _db.SaveChangesAsync(cancellationToken);
        if (moved) await AppointmentNotices.MovedAsync(_db, entity, cancellationToken);

        return await AppointmentDto.Project(_db, _db.Appointments.AsNoTracking().Where(x => x.Id == entity.Id)).SingleAsync(cancellationToken);
    }
}
