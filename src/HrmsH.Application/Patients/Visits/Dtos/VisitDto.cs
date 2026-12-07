using HrmsH.Domain.Patients;

namespace HrmsH.Application.Patients.Visits.Dtos;

public sealed class VisitServiceDto
{
    public int Id { get; init; }
    public int ServiceItemId { get; init; }
    public string? ServiceName { get; init; }
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public string? Notes { get; init; }
    public bool IsBilled { get; init; }
}

public sealed class VisitDto
{
    public int Id { get; init; }
    public int? FacilityId { get; init; }
    public int PatientId { get; init; }
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public string? PatientName { get; init; }
    public VisitStatus Status { get; init; }
    public DateTime? CompletedAt { get; init; }
    public int? AppointmentId { get; init; }
    public int? QueueTicketId { get; init; }
    public bool HasPrescription { get; init; }
    public DateTime VisitDate { get; init; }
    public string VisitFormTemplate { get; init; } = VisitFormTemplates.General;
    public string? ClinicalDataJson { get; init; }
    public string? ChiefComplaint { get; init; }
    public string? Notes { get; init; }
    public string? Diagnosis { get; init; }
    public string? DiagnosisCode { get; init; }

    public IReadOnlyList<VisitServiceDto> Services { get; init; } = Array.Empty<VisitServiceDto>();
}
