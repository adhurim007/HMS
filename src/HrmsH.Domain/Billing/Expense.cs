using HrmsH.Domain.Common;

namespace HrmsH.Domain.Billing;

/// <summary>Expense category of a hospital (rent, salaries, utilities, medical supplies…).</summary>
public class ExpenseCategory : BaseEntity
{
    public int? HospitalId { get; set; }
    public string Name { get; set; } = default!;
    /// <summary>Account code in the accountant's chart of accounts, used by the export (optional).</summary>
    public string? AccountCode { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// A cost of the hospital. Unpaid expenses are payables; a cash payment made from the till is linked to the open cash
/// register shift and lowers the cash expected at closing.
/// </summary>
public class Expense : BaseEntity
{
    public int? HospitalId { get; set; }
    public int? FacilityId { get; set; }
    public int CategoryId { get; set; }
    public ExpenseCategory Category { get; set; } = default!;
    /// <summary>Pharmacy supplier, when the cost is from one.</summary>
    public int? SupplierId { get; set; }
    /// <summary>Who is paid, when not a registered supplier.</summary>
    public string? PayeeName { get; set; }

    public DateTime ExpenseDate { get; set; }
    public string Description { get; set; } = default!;
    public decimal Amount { get; set; }
    /// <summary>The supplier's invoice or receipt number.</summary>
    public string? DocumentNumber { get; set; }
    public DateTime? DueDate { get; set; }

    public DateTime? PaidAt { get; set; }
    public string? PaymentMethod { get; set; }
    public string? PaymentReference { get; set; }
    public int? CashRegisterSessionId { get; set; }

    public string? RecordedByName { get; set; }
    public string? Notes { get; set; }
}

/// <summary>
/// The finance close of one business day (per facility, or the whole hospital when <see cref="FacilityId"/> is null):
/// the day's figures as confirmed by the person who closed it. Expenses dated on a closed day can no longer be changed.
/// </summary>
public class DailyClosing : BaseEntity
{
    public int? HospitalId { get; set; }
    public int? FacilityId { get; set; }
    public DateOnly BusinessDate { get; set; }

    public int InvoicesCount { get; set; }
    public decimal InvoicedTotal { get; set; }
    public decimal CollectedTotal { get; set; }
    public decimal CashCollected { get; set; }
    public decimal RefundsTotal { get; set; }
    public decimal DiscountsTotal { get; set; }
    public decimal CreditNotesTotal { get; set; }
    public decimal ExpensesTotal { get; set; }
    public decimal ExpensesPaidTotal { get; set; }
    public decimal CashDifference { get; set; }

    public DateTime ClosedAt { get; set; }
    public int? ClosedByUserId { get; set; }
    public string? ClosedByName { get; set; }
    public string? Note { get; set; }
}
