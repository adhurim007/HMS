using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Appointments;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments.Commands;

public sealed class ChangeAppointmentStatusCommandHandler : IRequestHandler<ChangeAppointmentStatusCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;
    private readonly IDateTime _clock;

    public ChangeAppointmentStatusCommandHandler(IHrmsDbContext db, ICurrentClinician clinician, IDateTime clock)
    {
        _clinician = clinician;
        _clock = clock;
        _db = db;
    }

    public async Task Handle(ChangeAppointmentStatusCommand request, CancellationToken cancellationToken)
    {
        var entity = await _db.Appointments
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        if (entity is null)
            throw new NotFoundException("Appointment not found.");

        await _clinician.EnsureOwnsAsync(entity.DoctorId, "appointment", cancellationToken);
        if (!Enum.IsDefined(request.Status))
            throw new InvalidOperationException("Unknown appointment status.");
        // Completed and cancelled are final; re-book instead of resurrecting them.
        if (entity.Status != request.Status && entity.Status is AppointmentStatus.Completed or AppointmentStatus.Cancelled)
            throw new InvalidOperationException(Tr.T("A completed or cancelled appointment can no longer change status."));

        var changed = entity.Status != request.Status;
        if (changed && request.Status == AppointmentStatus.NoShow && entity.ScheduledStart > AppointmentRules.LocalNow(_clock))
            throw new InvalidOperationException(Tr.T("The appointment has not started yet."));

        entity.Status = request.Status;
        if (request.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow))
            entity.StatusReason = null;
        else if (!string.IsNullOrWhiteSpace(request.Reason))
            entity.StatusReason = request.Reason.Trim();
        await _db.SaveChangesAsync(cancellationToken);

        if (changed && request.Status == AppointmentStatus.Cancelled)
            await AppointmentNotices.CancelledAsync(_db, entity, cancellationToken);
    }
}

