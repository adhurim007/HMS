using HrmsH.Domain.Billing;

namespace HrmsH.Application.Billing.CashRegister;

public sealed class CashRegisterMethodTotalDto
{
    public required string Method { get; init; }
    public int Count { get; init; }
    public decimal Amount { get; init; }
}

public sealed class CashRegisterPaymentDto
{
    public int Id { get; init; }
    public int InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    public string PatientName { get; init; } = string.Empty;
    public DateTime PaymentDate { get; init; }
    public decimal Amount { get; init; }
    public string? Method { get; init; }
    public string? Reference { get; init; }
}

public sealed class CashRegisterSessionDto
{
    public int Id { get; init; }
    public int? FacilityId { get; init; }
    public CashRegisterSessionStatus Status { get; init; }

    public int OpenedByUserId { get; init; }
    public required string OpenedByName { get; init; }
    public DateTime OpenedAt { get; init; }
    public decimal OpeningBalance { get; init; }
    public string? OpeningNotes { get; init; }

    public string? ClosedByName { get; init; }
    public DateTime? ClosedAt { get; init; }
    public decimal? CountedCash { get; init; }
    public string? ClosingNotes { get; init; }

    /// <summary>Total of all payments taken in the shift (any method).</summary>
    public decimal TotalCollected { get; init; }
    /// <summary>Cash payments taken in the shift.</summary>
    public decimal CashCollected { get; init; }
    /// <summary>Cash paid out of the till for expenses during the shift.</summary>
    public decimal CashPaidOut { get; init; }
    /// <summary>Opening balance + cash collected − cash paid out.</summary>
    public decimal ExpectedCash { get; init; }
    /// <summary>Counted - expected (only once closed). Negative means a shortage.</summary>
    public decimal? Difference { get; init; }
    public int PaymentsCount { get; init; }

    public IReadOnlyList<CashRegisterMethodTotalDto> ByMethod { get; init; } = [];
    public IReadOnlyList<CashRegisterPaymentDto> Payments { get; init; } = [];
}
