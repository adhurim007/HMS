using HrmsH.Application.Billing.Invoices.Dtos;
using MediatR;

namespace HrmsH.Application.Pharmacy.Sales.Commands;

public sealed record PharmacySaleItemInput(
    int ProductId,
    int Quantity);

/// <param name="SafetyOverrideReason">Why the medicines are sold despite an allergy conflict or a major interaction.</param>
public sealed record CreatePharmacySaleCommand(
    int PatientId,
    IReadOnlyList<PharmacySaleItemInput> Items,
    string? SafetyOverrideReason = null) : IRequest<InvoiceDto>
{
    /// <summary>Set by prescription dispensing, which has already run the safety check. Never read from a request.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SafetyChecked { get; init; }
}

