using HrmsH.Application.Common.Security;
using HrmsH.Application.Appointments.Dtos;
using MediatR;

namespace HrmsH.Application.Appointments.Commands;

public sealed record CreateAppointmentCommand(
    int? FacilityId,
    int PatientId,
    int? DoctorId,
    int? DepartmentId,
    DateTime ScheduledStart,
    DateTime? ScheduledEnd,
    string? Reason) : IFacilityScopedRequest, IRequest<AppointmentDto>;

