using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Expenses;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Insurance;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Payments;

/// <summary>The rules every payment, installment, refund and reversal shares.</summary>
public static class PaymentRules
{
    public const string BankTransfer = "Bank Transfer";

    /// <summary>How a patient pays. Insurers pay only through their claims.</summary>
    public static readonly IReadOnlyList<string> PatientMethods = [CashRegisterCalculator.CashMethod, "Card", "POS", BankTransfer];

    public static bool IsPatientMethod(string? method) =>
        string.IsNullOrWhiteSpace(method) || PatientMethods.Contains(method.Trim(), StringComparer.OrdinalIgnoreCase);

    private static readonly string[] BillingRoles =
        [Domain.Identity.SystemRoles.SuperAdmin, Domain.Identity.SystemRoles.HospitalAdmin, Domain.Identity.SystemRoles.Manager, Domain.Identity.SystemRoles.Reception, Domain.Identity.SystemRoles.Finance];

    /// <summary>The pharmacist collects what the pharmacy sold; every other invoice is the desk's.</summary>
    public static async Task EnsureMayHandleAsync(IHrmsDbContext db, ICurrentUserService user, int invoiceId, CancellationToken ct)
    {
        if (user.IsSuperAdmin || !user.IsInRole(Domain.Identity.SystemRoles.Pharmacist) || BillingRoles.Any(user.IsInRole)) return;
        var lines = db.InvoiceItems.Where(i => i.InvoiceId == invoiceId);
        if (!await lines.AnyAsync(ct) || await lines.AnyAsync(i => i.ProductId == null, ct))
            throw new Common.Exceptions.ForbiddenAccessException("The pharmacy takes payment only for its own sales; send the patient to reception.");
    }

    public static bool NeedsReference(string? method) => string.Equals(method?.Trim(), BankTransfer, StringComparison.OrdinalIgnoreCase);

    /// <summary>The method's one spelling (empty = cash).</summary>
    public static string Method(string? method) =>
        string.IsNullOrWhiteSpace(method)
            ? CashRegisterCalculator.CashMethod
            : PatientMethods.FirstOrDefault(m => string.Equals(m, method.Trim(), StringComparison.OrdinalIgnoreCase))
              ?? throw new InvalidOperationException("Choose how the patient pays: cash, card, POS or bank transfer.");

    /// <summary>What the patient still owes; the insurer's share is settled through the claim.</summary>
    public static async Task<decimal> OutstandingAsync(IHrmsDbContext db, Invoice invoice, CancellationToken ct)
    {
        var patientPaid = await InsuranceMath.PatientPaidAsync(db, invoice.Id, ct);
        return Math.Max(0, Math.Min(invoice.TotalAmount - invoice.PaidAmount, invoice.PatientAmount - patientPaid));
    }

    /// <summary>Why the invoice takes no payment now (null when it does).</summary>
    public static string? CannotPay(Invoice invoice) => invoice.Status switch
    {
        InvoiceStatus.Cancelled => "Cannot add payment to a cancelled invoice.",
        InvoiceStatus.Draft => "The invoice is still a draft; issue it before taking a payment.",
        _ => invoice.PaidAmount >= invoice.TotalAmount ? "Invoice is already fully paid." : null
    };

    /// <summary>
    /// The moment of the payment in UTC. The screens send a calendar day: today means now, an earlier day means noon of that day,
    /// so the payment never slips into the neighbouring day's close.
    /// </summary>
    public static DateTime ResolveDate(DateTime? requested, Invoice invoice, IDateTime clock)
    {
        var now = clock.UtcNow;
        if (requested is not DateTime d) return now;
        var tz = clock.LocalTimeZone;
        var today = ExpenseData.LocalDay(now, tz);
        var dateOnly = d.Kind == DateTimeKind.Unspecified && d.TimeOfDay == TimeSpan.Zero;
        var day = dateOnly ? DateOnly.FromDateTime(d) : ExpenseData.LocalDay(ExpenseData.Utc(d), tz);
        if (day > today) throw new InvalidOperationException("The payment date cannot be in the future.");
        if (day < ExpenseData.LocalDay(invoice.InvoiceDate, tz)) throw new InvalidOperationException("The payment date cannot be before the invoice date.");
        if (day == today) return now;
        return dateOnly ? DailyCloseMath.LocalDayStartUtc(d, tz).AddHours(12) : ExpenseData.Utc(d);
    }

    /// <summary>Money cannot move in or out of a day that finance already closed.</summary>
    public static async Task EnsureOpenDayAsync(IHrmsDbContext db, DateTime dateUtc, int? facilityId, IDateTime clock, CancellationToken ct)
    {
        var day = ExpenseData.LocalDay(dateUtc, clock.LocalTimeZone);
        if (await db.DailyClosings.AnyAsync(c => c.BusinessDate == day && (c.FacilityId == null || c.FacilityId == facilityId), ct))
            throw new InvalidOperationException(Tr.F("The day {0} is closed; no payment can be recorded on it. An administrator can reopen the day.", day.ToString("dd.MM.yyyy")));
    }

    /// <summary>The user's open shift. Cash needs one, otherwise the money would be in nobody's drawer.</summary>
    public static async Task<int?> SessionForAsync(IHrmsDbContext db, int? userId, string method, CancellationToken ct)
    {
        var session = await CashRegisterCalculator.FindOpenSessionIdAsync(db, userId, ct);
        if (session is null && CashRegisterCalculator.IsCash(method))
            throw new InvalidOperationException("Open your cash register shift before taking or returning cash.");
        return session;
    }

    /// <summary>Keeps laboratory orders in step with the invoices that bill them: paid when the patient owes nothing more on them.</summary>
    public static async Task SyncLaboratoryAsync(IHrmsDbContext db, int invoiceId, string? method, IDateTime clock, CancellationToken ct)
    {
        var orderIds = await db.InvoiceItems.Where(x => x.InvoiceId == invoiceId && x.LaboratoryOrderItemId != null)
            .Join(db.LaboratoryOrderItems, x => x.LaboratoryOrderItemId, l => (int?)l.Id, (x, l) => l.LaboratoryOrderId).Distinct().ToListAsync(ct);
        foreach (var orderId in orderIds)
        {
            var order = await db.LaboratoryOrders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId, ct);
            if (order is null || order.Status == LaboratoryOrderStatus.Cancelled) continue;
            var priced = order.Items.Where(i => !i.IsDeleted && i.Price > 0).Select(i => i.Id).ToList();
            var lines = await db.InvoiceItems.Where(x => x.LaboratoryOrderItemId != null && priced.Contains(x.LaboratoryOrderItemId.Value))
                .Select(x => new { ItemId = x.LaboratoryOrderItemId!.Value, x.InvoiceId }).ToListAsync(ct);
            var settled = new HashSet<int>();
            foreach (var group in lines.GroupBy(x => x.InvoiceId))
            {
                var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == group.Key, ct);
                if (invoice is not null && invoice.Status != InvoiceStatus.Cancelled && await OutstandingAsync(db, invoice, ct) <= 0)
                    settled.UnionWith(group.Select(x => x.ItemId));
            }

            var paid = priced.All(settled.Contains);
            if (paid && !order.IsPaid)
            {
                order.IsPaid = true;
                order.PaidAt = clock.UtcNow;
                order.PaymentMethod = method;
                if (order.Status == LaboratoryOrderStatus.Ordered) order.Status = LaboratoryOrderStatus.Paid;
            }
            else if (!paid && order.IsPaid)
            {
                order.IsPaid = false;
                order.PaidAt = null;
                order.PaymentMethod = null;
                if (order.Status == LaboratoryOrderStatus.Paid) order.Status = LaboratoryOrderStatus.Ordered;
            }
        }
        if (orderIds.Count > 0) await db.SaveChangesAsync(ct);
    }
}

/// <summary>Keeps an invoice's installment plan in step with the money that comes in or goes back.</summary>
public static class InstallmentAllocation
{
    /// <summary>Spreads a payment over the open installments, the oldest first.</summary>
    public static void Apply(InstallmentPlan plan, decimal amount)
    {
        foreach (var item in plan.Items.Where(i => !i.IsDeleted).OrderBy(i => i.DueDate).ThenBy(i => i.Id))
        {
            if (amount <= 0) break;
            var take = Math.Min(amount, item.Amount - item.PaidAmount);
            if (take <= 0) continue;
            item.PaidAmount += take;
            amount -= take;
        }
        Refresh(plan);
    }

    /// <summary>Takes a returned amount off the installments: off the one it was paid for first, then off the latest ones.</summary>
    public static void Revert(InstallmentPlan plan, decimal amount, int? installmentItemId)
    {
        foreach (var item in plan.Items.Where(i => !i.IsDeleted)
                     .OrderByDescending(i => i.Id == installmentItemId).ThenByDescending(i => i.DueDate).ThenByDescending(i => i.Id))
        {
            if (amount <= 0) break;
            var take = Math.Min(amount, item.PaidAmount);
            item.PaidAmount -= take;
            amount -= take;
        }
        Refresh(plan);
    }

    public static void Refresh(InstallmentPlan plan)
    {
        var items = plan.Items.Where(i => !i.IsDeleted).ToList();
        foreach (var i in items)
            i.Status = i.PaidAmount >= i.Amount ? InstallmentItemStatus.Paid
                : i.PaidAmount > 0 ? InstallmentItemStatus.PartiallyPaid
                : InstallmentItemStatus.Pending;
        if (plan.Status != InstallmentPlanStatus.Cancelled)
            plan.Status = items.All(i => i.Status == InstallmentItemStatus.Paid) ? InstallmentPlanStatus.Completed : InstallmentPlanStatus.Active;
    }
}
