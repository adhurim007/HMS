using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Visits.Commands;

public sealed class DeleteVisitCommandHandler : IRequestHandler<DeleteVisitCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentClinician _clinician;

    public DeleteVisitCommandHandler(IHrmsDbContext db, ICurrentClinician clinician)
    {
        _db = db;
        _clinician = clinician;
    }

    public async Task Handle(DeleteVisitCommand request, CancellationToken cancellationToken)
    {
        var entity = await _db.Visits.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (entity is null)
            throw new NotFoundException("Visit not found.");
        await _clinician.EnsureOwnsAsync(entity.DoctorId, "visit", cancellationToken);

        // Deleting a visit must not orphan what was billed or handed out from it.
        if (await _db.VisitServices.AnyAsync(s => s.VisitId == entity.Id && s.IsBilled, cancellationToken))
            throw new InvalidOperationException(HrmsH.Application.Common.Localization.Tr.T("This visit has billed services and cannot be deleted."));
        if (await _db.Prescriptions.AnyAsync(p => p.VisitId == entity.Id && p.Status == HrmsH.Domain.Patients.PrescriptionStatus.Dispensed, cancellationToken))
            throw new InvalidOperationException(HrmsH.Application.Common.Localization.Tr.T("This visit has a dispensed prescription and cannot be deleted."));
        if (await _db.LaboratoryOrders.AnyAsync(o => o.VisitId == entity.Id && o.Status != HrmsH.Domain.Diagnostics.LaboratoryOrderStatus.Cancelled, cancellationToken))
            throw new InvalidOperationException("This visit has laboratory orders; cancel them before deleting the visit.");

        entity.IsDeleted = true;
        await _db.SaveChangesAsync(cancellationToken);
    }
}
