using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Appointments;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Appointments.Commands;

public sealed class ChangeAppointmentStatusCommandHandler : IRequestHandler<ChangeAppointmentStatusCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public ChangeAppointmentStatusCommandHandler(IHrmsDbContext db, ICurrentClinician clinician)
    {
        _clinician = clinician;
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
            throw new InvalidOperationException($"A {entity.Status.ToString().ToLowerInvariant()} appointment can no longer change status.");

        entity.Status = request.Status;
        await _db.SaveChangesAsync(cancellationToken);
    }
}

