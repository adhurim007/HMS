using HrmsH.Application.Abstractions;
using HrmsH.Domain.Billing;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.CashRegister;

/// <summary>Shared queries and totals for cash register shifts.</summary>
public static class CashRegisterCalculator
{
    public const string CashMethod = "Cash";

    /// <summary>A cashier (reception, pharmacy, laboratory) sees their own shifts; finance and management see everyone's.</summary>
    public static bool OwnShiftsOnly(HrmsH.Application.Common.Interfaces.ICurrentUserService user) =>
        !user.IsSuperAdmin && !user.IsHospitalAdmin
        && !new[] { Domain.Identity.SystemRoles.HospitalAdmin, Domain.Identity.SystemRoles.Manager, Domain.Identity.SystemRoles.Finance }.Any(user.IsInRole);

    public static bool IsCash(string? method) =>
        string.IsNullOrWhiteSpace(method) ||
        string.Equals(method.Trim(), CashMethod, StringComparison.OrdinalIgnoreCase);

    /// <summary>Id of the shift currently open for this user, if any.</summary>
    public static Task<int?> FindOpenSessionIdAsync(IHrmsDbContext db, int? userId, CancellationToken ct)
    {
        if (userId is null)
            return Task.FromResult<int?>(null);

        return db.CashRegisterSessions
            .Where(s => s.OpenedByUserId == userId && s.Status == CashRegisterSessionStatus.Open)
            .OrderByDescending(s => s.OpenedAt)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync(ct);
    }

    public static async Task<CashRegisterSessionDto> BuildDtoAsync(
        IHrmsDbContext db,
        CashRegisterSession session,
        bool includePayments,
        CancellationToken ct)
    {
        var byMethodRaw = await db.Payments
            .AsNoTracking()
            .Where(p => p.CashRegisterSessionId == session.Id)
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Count = g.Count(), Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        var byMethod = byMethodRaw
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Method) ? CashMethod : x.Method.Trim())
            .Select(g => new CashRegisterMethodTotalDto
            {
                Method = g.Key,
                Count = g.Sum(x => x.Count),
                Amount = g.Sum(x => x.Amount)
            })
            .OrderByDescending(x => x.Amount)
            .ToList();

        var total = byMethod.Sum(x => x.Amount);
        var cash = byMethod.Where(x => IsCash(x.Method)).Sum(x => x.Amount);
        var paidOut = await db.Expenses.AsNoTracking()
            .Where(e => e.CashRegisterSessionId == session.Id)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
        var expected = session.OpeningBalance + cash - paidOut;
        var closed = session.Status == CashRegisterSessionStatus.Closed;

        IReadOnlyList<CashRegisterPaymentDto> payments = [];
        if (includePayments)
        {
            payments = await db.Payments
                .AsNoTracking()
                .Where(p => p.CashRegisterSessionId == session.Id)
                .OrderByDescending(p => p.PaymentDate)
                .Select(p => new CashRegisterPaymentDto
                {
                    Id = p.Id,
                    InvoiceId = p.InvoiceId,
                    InvoiceNumber = p.Invoice.InvoiceNumber,
                    PatientName = db.Patients
                        .Where(x => x.Id == p.Invoice.PatientId)
                        .Select(x => x.FullName)
                        .FirstOrDefault() ?? string.Empty,
                    PaymentDate = DateTime.SpecifyKind(p.PaymentDate, DateTimeKind.Utc),
                    Amount = p.Amount,
                    Method = p.Method,
                    Reference = p.Reference
                })
                .ToListAsync(ct);
        }

        return new CashRegisterSessionDto
        {
            Id = session.Id,
            FacilityId = session.FacilityId,
            Status = session.Status,
            OpenedByUserId = session.OpenedByUserId,
            OpenedByName = session.OpenedByName,
            OpenedAt = DateTime.SpecifyKind(session.OpenedAt, DateTimeKind.Utc),
            OpeningBalance = session.OpeningBalance,
            OpeningNotes = session.OpeningNotes,
            ClosedByName = session.ClosedByName,
            ClosedAt = session.ClosedAt is DateTime closedAt ? DateTime.SpecifyKind(closedAt, DateTimeKind.Utc) : null,
            CountedCash = session.CountedCash,
            ClosingNotes = session.ClosingNotes,
            TotalCollected = closed ? session.TotalCollected ?? total : total,
            CashCollected = cash,
            CashPaidOut = paidOut,
            ExpectedCash = closed ? session.ExpectedCash ?? expected : expected,
            Difference = session.Difference,
            PaymentsCount = byMethod.Sum(x => x.Count),
            ByMethod = byMethod,
            Payments = payments
        };
    }
}
