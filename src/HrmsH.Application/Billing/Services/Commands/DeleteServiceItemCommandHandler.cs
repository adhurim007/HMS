using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Services.Commands;

public sealed class DeleteServiceItemCommandHandler : IRequestHandler<DeleteServiceItemCommand>
{
    private readonly IHrmsDbContext _db;

    public DeleteServiceItemCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task Handle(DeleteServiceItemCommand request, CancellationToken cancellationToken)
    {
        var entity = await _db.ServiceItems.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (entity is null)
            throw new NotFoundException("Service item not found.");
        if (await _db.Appointments.AnyAsync(a => a.ServiceItemId == entity.Id && a.ScheduledStart >= DateTime.UtcNow.Date &&
                (a.Status == Domain.Appointments.AppointmentStatus.Pending || a.Status == Domain.Appointments.AppointmentStatus.Confirmed), cancellationToken))
            throw new InvalidOperationException("The service has upcoming appointments and cannot be deleted. Deactivate it instead.");
        entity.IsDeleted = true;
        await _db.SaveChangesAsync(cancellationToken);
    }
}
