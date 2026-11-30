using HrmsH.Application.Common.Security;
using HrmsH.Application.Billing.Installments.Dtos;
using MediatR;

namespace HrmsH.Application.Billing.Installments.Queries;

public sealed record GetPatientPaymentHistoryQuery(int PatientId, int? FacilityId = null) : IFacilityScopedRequest, IRequest<PatientPaymentHistoryDto>;
