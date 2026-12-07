using HrmsH.Application.Abstractions;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Queue;

namespace HrmsH.Application.Appointments.Dtos;

public sealed class AppointmentDto
{
    public int Id { get; init; }
    public int? FacilityId { get; init; }
    public int PatientId { get; init; }
    public string? PatientName { get; init; }
    public string? MedicalRecordNumber { get; init; }
    public string? PatientPhone { get; init; }
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public int? ServiceItemId { get; init; }
    public string? ServiceName { get; init; }
    public DateTime ScheduledStart { get; init; }
    public DateTime? ScheduledEnd { get; init; }
    public AppointmentStatus Status { get; init; }
    public string? Reason { get; init; }
    public string? StatusReason { get; init; }

    /// <summary>The visit started from this appointment.</summary>
    public int? VisitId { get; init; }
    public VisitStatus? VisitStatus { get; init; }
    /// <summary>The patient has arrived and is in the waiting room.</summary>
    public string? TicketPrefix { get; init; }
    public int? TicketNumber { get; init; }
    public QueueTicketStatus? TicketStatus { get; init; }
    public string? TicketCode => TicketNumber is int n ? $"{TicketPrefix}-{n:D3}" : null;
    /// <summary>How often the patient did not turn up.</summary>
    public int NoShowCount { get; init; }
    public bool HasUnbilledServices { get; init; }

    public static IQueryable<AppointmentDto> Project(IHrmsDbContext db, IQueryable<Appointment> q) => q.Select(x => new AppointmentDto
    {
        Id = x.Id,
        FacilityId = x.FacilityId,
        PatientId = x.PatientId,
        PatientName = db.Patients.Where(p => p.Id == x.PatientId).Select(p => p.FullName).FirstOrDefault(),
        MedicalRecordNumber = db.Patients.Where(p => p.Id == x.PatientId).Select(p => p.MedicalRecordNumber).FirstOrDefault(),
        PatientPhone = db.Patients.Where(p => p.Id == x.PatientId).Select(p => p.Phone).FirstOrDefault(),
        DoctorId = x.DoctorId,
        DoctorName = db.StaffMembers.Where(s => s.Id == x.DoctorId).Select(s => s.FullName).FirstOrDefault(),
        DepartmentId = x.DepartmentId,
        DepartmentName = db.Departments.Where(d => d.Id == x.DepartmentId).Select(d => d.Name).FirstOrDefault(),
        ServiceItemId = x.ServiceItemId,
        ServiceName = db.ServiceItems.Where(s => s.Id == x.ServiceItemId).Select(s => s.Name).FirstOrDefault(),
        ScheduledStart = x.ScheduledStart,
        ScheduledEnd = x.ScheduledEnd,
        Status = x.Status,
        Reason = x.Reason,
        StatusReason = x.StatusReason,
        VisitId = db.Visits.Where(v => v.AppointmentId == x.Id).OrderByDescending(v => v.Id).Select(v => (int?)v.Id).FirstOrDefault(),
        VisitStatus = db.Visits.Where(v => v.AppointmentId == x.Id).OrderByDescending(v => v.Id).Select(v => (VisitStatus?)v.Status).FirstOrDefault(),
        TicketPrefix = db.QueueTickets.Where(t => t.AppointmentId == x.Id && t.Status != QueueTicketStatus.Cancelled).OrderByDescending(t => t.Id).Select(t => t.Prefix).FirstOrDefault(),
        TicketNumber = db.QueueTickets.Where(t => t.AppointmentId == x.Id && t.Status != QueueTicketStatus.Cancelled).OrderByDescending(t => t.Id).Select(t => (int?)t.Number).FirstOrDefault(),
        TicketStatus = db.QueueTickets.Where(t => t.AppointmentId == x.Id && t.Status != QueueTicketStatus.Cancelled).OrderByDescending(t => t.Id).Select(t => (QueueTicketStatus?)t.Status).FirstOrDefault(),
        NoShowCount = db.Appointments.Count(a => a.PatientId == x.PatientId && a.Status == AppointmentStatus.NoShow),
        HasUnbilledServices = db.VisitServices.Any(s => !s.IsBilled && db.Visits.Any(v => v.Id == s.VisitId && v.AppointmentId == x.Id))
    });
}
