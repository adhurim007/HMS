using HrmsH.Application.Common.Security;
using HrmsH.Application.Common.Models;
using HrmsH.Domain.Patients;
using MediatR;

namespace HrmsH.Application.Patients.Visits.Queries;

public sealed record GetVisitsQuery(
    int? FacilityId,
    int? PatientId,
    int? DoctorId,
    DateTime? From,
    DateTime? To,
    int Page = 1,
    int PageSize = 20,
    string? SortBy = "VisitDate",
    bool SortDescending = true,
    string? Search = null,
    VisitStatus? Status = null) : IFacilityScopedRequest, IRequest<PagedResult<VisitListDto>>;

public sealed class VisitListDto
{
    public int Id { get; init; }
    public int? FacilityId { get; init; }
    public int PatientId { get; init; }
    public string? PatientName { get; init; }
    public string? MedicalRecordNumber { get; init; }
    public int? DoctorId { get; init; }
    public string? DoctorName { get; init; }
    public VisitStatus Status { get; init; }
    public bool HasPrescription { get; init; }
    public DateTime VisitDate { get; init; }
    public string VisitFormTemplate { get; init; } = VisitFormTemplates.General;
    public string? ChiefComplaint { get; init; }
    public string? Diagnosis { get; init; }
}
