using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Timeline;

public sealed record GetPatientTimelineQuery(int PatientId, int Take = 200) : IRequest<PatientTimelineDto>;

public sealed class PatientTimelineDto
{
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string? Allergies { get; init; }
    public string? ChronicConditions { get; init; }
    public DateTime? LastVisitAt { get; init; }
    public int VisitCount { get; init; }
    public decimal? OutstandingBalance { get; init; }
    public int AbnormalLabResults { get; init; }
    public IReadOnlyList<TimelineEventDto> Events { get; init; } = [];
}

public sealed class TimelineEventDto
{
    /// <summary>visit | appointment | lab | prescription | invoice | payment</summary>
    public required string Type { get; init; }
    public int Id { get; init; }
    public DateTime At { get; init; }
    public required string Title { get; init; }
    public string? Detail { get; init; }
    public string? Status { get; init; }
    /// <summary>info | success | warning | danger | secondary</summary>
    public string Tone { get; init; } = "secondary";
    public string? Route { get; init; }
}

/// <summary>
/// One chronological view of everything that happened to a patient: visits, appointments,
/// lab orders (with abnormal results highlighted), prescriptions, invoices and payments.
/// Money is included only for roles that may see billing.
/// </summary>
public sealed class GetPatientTimelineQueryHandler : IRequestHandler<GetPatientTimelineQuery, PatientTimelineDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetPatientTimelineQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<PatientTimelineDto> Handle(GetPatientTimelineQuery request, CancellationToken ct)
    {
        var patient = await _db.Patients.AsNoTracking()
            .Where(p => p.Id == request.PatientId)
            .Select(p => new { p.Id, p.FullName, p.Allergies, p.ChronicConditions })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Patient not found.");

        var pid = patient.Id;
        var take = Math.Clamp(request.Take, 10, 500);
        var events = new List<TimelineEventDto>();

        var staffNames = _db.StaffMembers.AsNoTracking();

        // Visits
        var visits = await _db.Visits.AsNoTracking()
            .Where(v => v.PatientId == pid)
            .OrderByDescending(v => v.VisitDate).Take(take)
            .Select(v => new
            {
                v.Id, v.VisitDate, v.Diagnosis, v.ChiefComplaint,
                Doctor = staffNames.Where(s => s.Id == v.DoctorId).Select(s => s.FullName).FirstOrDefault()
            })
            .ToListAsync(ct);
        events.AddRange(visits.Select(v => new TimelineEventDto
        {
            Type = "visit",
            Id = v.Id,
            At = v.VisitDate,
            Title = "Visit" + (v.Doctor is null ? "" : $" · {v.Doctor}"),
            Detail = Join(v.ChiefComplaint is null ? null : "Complaint: " + v.ChiefComplaint,
                          v.Diagnosis is null ? null : "Diagnosis: " + v.Diagnosis),
            Tone = "info",
            Route = $"/visits/{v.Id}/prescription"
        }));

        // Appointments
        var appointments = await _db.Appointments.AsNoTracking()
            .Where(a => a.PatientId == pid)
            .OrderByDescending(a => a.ScheduledStart).Take(take)
            .Select(a => new
            {
                a.Id, a.ScheduledStart, a.Status, a.Reason,
                Doctor = staffNames.Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefault()
            })
            .ToListAsync(ct);
        events.AddRange(appointments.Select(a => new TimelineEventDto
        {
            Type = "appointment",
            Id = a.Id,
            At = a.ScheduledStart,
            Title = "Appointment" + (a.Doctor is null ? "" : $" · {a.Doctor}"),
            Detail = a.Reason,
            Status = a.Status.ToString(),
            Tone = a.Status switch
            {
                Domain.Appointments.AppointmentStatus.Completed => "success",
                Domain.Appointments.AppointmentStatus.Cancelled => "secondary",
                Domain.Appointments.AppointmentStatus.NoShow => "danger",
                _ => "warning"
            },
            Route = "/appointments"
        }));

        // Laboratory orders with result flags
        var labs = await _db.LaboratoryOrders.AsNoTracking()
            .Where(o => o.PatientId == pid)
            .OrderByDescending(o => o.OrderedAt).Take(take)
            .Select(o => new
            {
                o.Id, o.OrderedAt, o.Status, o.Priority,
                Tests = o.Items.Select(i => i.DiagnosticTest.Name).ToList(),
                Abnormal = o.Items.SelectMany(i => i.Results)
                    .Count(r => r.Flag != LaboratoryResultFlag.Normal),
                Critical = o.Items.SelectMany(i => i.Results)
                    .Count(r => r.Flag == LaboratoryResultFlag.Critical),
            })
            .ToListAsync(ct);
        events.AddRange(labs.Select(o => new TimelineEventDto
        {
            Type = "lab",
            Id = o.Id,
            At = o.OrderedAt,
            Title = $"Lab order #{o.Id}" + (o.Priority >= LabPriority.High ? $" · {o.Priority}" : ""),
            Detail = Join(string.Join(", ", o.Tests.Take(6)) + (o.Tests.Count > 6 ? $" +{o.Tests.Count - 6}" : ""),
                          o.Abnormal > 0 ? $"{o.Abnormal} abnormal result(s)" : null),
            Status = o.Status.ToString(),
            Tone = o.Critical > 0 ? "danger" : o.Abnormal > 0 ? "warning" : "success",
            Route = "/diagnostics/laboratory-orders"
        }));

        // Prescriptions
        var prescriptions = await _db.Prescriptions.AsNoTracking()
            .Where(p => p.PatientId == pid)
            .OrderByDescending(p => p.CreatedAt).Take(take)
            .Select(p => new { p.Id, p.VisitId, p.CreatedAt, p.Status, Items = p.Items.Select(i => i.ProductName).ToList() })
            .ToListAsync(ct);
        events.AddRange(prescriptions.Select(p => new TimelineEventDto
        {
            Type = "prescription",
            Id = p.Id,
            At = p.CreatedAt,
            Title = $"Prescription ({p.Items.Count} item{(p.Items.Count == 1 ? "" : "s")})",
            Detail = string.Join(", ", p.Items.Take(5)),
            Status = p.Status.ToString(),
            Tone = p.Status == Domain.Patients.PrescriptionStatus.Dispensed ? "success" : "info",
            Route = $"/visits/{p.VisitId}/prescription"
        }));

        decimal? outstanding = null;
        var canSeeMoney = new[]
        {
            SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager,
            SystemRoles.Finance, SystemRoles.Reception
        }.Any(_user.IsInRole);

        if (canSeeMoney)
        {
            var invoices = await _db.Invoices.AsNoTracking()
                .Where(i => i.PatientId == pid)
                .OrderByDescending(i => i.InvoiceDate).Take(take)
                .Select(i => new { i.Id, i.InvoiceNumber, i.InvoiceDate, i.TotalAmount, i.PaidAmount, i.Status })
                .ToListAsync(ct);
            events.AddRange(invoices.Select(i => new TimelineEventDto
            {
                Type = "invoice",
                Id = i.Id,
                At = i.InvoiceDate,
                Title = $"Invoice {i.InvoiceNumber}",
                Detail = $"{i.TotalAmount:0.00} € · paid {i.PaidAmount:0.00} €",
                Status = i.Status.ToString(),
                Tone = i.Status == Domain.Billing.InvoiceStatus.Paid ? "success" : "warning",
                Route = $"/patients/{pid}/billing"
            }));

            var invoiceIds = invoices.Select(i => i.Id).ToList();
            var payments = await _db.Payments.AsNoTracking()
                .Where(p => invoiceIds.Contains(p.InvoiceId))
                .OrderByDescending(p => p.PaymentDate).Take(take)
                .Select(p => new { p.Id, p.PaymentDate, p.Amount, p.Method, p.Invoice.InvoiceNumber })
                .ToListAsync(ct);
            events.AddRange(payments.Select(p => new TimelineEventDto
            {
                Type = "payment",
                Id = p.Id,
                At = p.PaymentDate,
                Title = $"Payment {p.Amount:0.00} €",
                Detail = $"{p.Method ?? "Cash"} · {p.InvoiceNumber}",
                Tone = "success",
                Route = $"/patients/{pid}/billing"
            }));

            outstanding = await _db.Invoices
                .Where(i => i.PatientId == pid && i.Status != Domain.Billing.InvoiceStatus.Cancelled)
                .SumAsync(i => (decimal?)(i.TotalAmount - i.PaidAmount), ct) ?? 0m;
        }

        return new PatientTimelineDto
        {
            PatientId = pid,
            PatientName = patient.FullName,
            Allergies = patient.Allergies,
            ChronicConditions = patient.ChronicConditions,
            LastVisitAt = visits.FirstOrDefault()?.VisitDate,
            VisitCount = await _db.Visits.CountAsync(v => v.PatientId == pid, ct),
            OutstandingBalance = outstanding,
            AbnormalLabResults = labs.Sum(l => l.Abnormal),
            Events = events.OrderByDescending(e => e.At).Take(take).ToList()
        };
    }

    private static string? Join(params string?[] parts)
    {
        var text = string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return text.Length == 0 ? null : text;
    }
}
