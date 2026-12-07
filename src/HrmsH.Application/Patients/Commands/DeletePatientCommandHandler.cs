using HrmsH.Application.Abstractions;
using HrmsH.Application.Appointments;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Appointments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Commands;

public sealed class DeletePatientCommandHandler : IRequestHandler<DeletePatientCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public DeletePatientCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task Handle(DeletePatientCommand request, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients.FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);
        if (patient is null)
            throw new NotFoundException("Patient not found.");

        if (await _db.Admissions.AnyAsync(a => a.PatientId == patient.Id && a.Status == Domain.Inpatient.AdmissionStatus.Admitted, cancellationToken))
            throw new InvalidOperationException("The patient is admitted; discharge them before deleting the record.");
        if (await _db.Invoices.AnyAsync(i => i.PatientId == patient.Id && i.Status != Domain.Billing.InvoiceStatus.Cancelled && i.PaidAmount < i.TotalAmount, cancellationToken))
            throw new InvalidOperationException("The patient has unpaid invoices and cannot be deleted.");
        var today = AppointmentRules.LocalNow(_clock).Date;
        if (await _db.Appointments.AnyAsync(a => a.PatientId == patient.Id && a.ScheduledStart >= today &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), cancellationToken))
            throw new InvalidOperationException("The patient has upcoming appointments; cancel them before deleting the record.");

        patient.IsDeleted = true;
        await _db.SaveChangesAsync(cancellationToken);
    }
}

