using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Discounts;

public sealed record InvoiceDiscountDto(
    int Id, int InvoiceId, string InvoiceNumber, string PatientName, decimal InvoiceTotal,
    DiscountKind Kind, decimal Value, decimal Amount, decimal Percent, string Reason, DiscountStatus Status,
    DateTime RequestedAt, string? RequestedByName, DateTime? DecidedAt, string? DecidedByName, string? DecisionNote);

/// <param name="LimitPercent">Largest discount the user gives without approval; null = no limit (managers and administrators).</param>
public sealed record DiscountLimitDto(decimal? LimitPercent, bool CanApprove);

public static class DiscountPolicy
{
    public static bool CanApprove(ICurrentUserService user) =>
        user.IsSuperAdmin || user.IsInRole(SystemRoles.HospitalAdmin) || user.IsInRole(SystemRoles.Manager);

    /// <summary>The user's limit in the given hospital (null = none). Finance has its own, higher limit.</summary>
    public static async Task<decimal?> LimitAsync(IHrmsDbContext db, ICurrentUserService user, int? hospitalId, CancellationToken ct)
    {
        if (CanApprove(user)) return null;
        var limits = await db.Hospitals.AsNoTracking().Where(h => h.Id == hospitalId)
            .Select(h => new { h.DiscountLimitStaffPercent, h.DiscountLimitFinancePercent }).FirstOrDefaultAsync(ct);
        var staff = limits?.DiscountLimitStaffPercent ?? 10m;
        var finance = limits?.DiscountLimitFinancePercent ?? 25m;
        return user.IsInRole(SystemRoles.Finance) ? Math.Max(staff, finance) : staff;
    }

    /// <summary>What the patient still owes on the invoice: the most a discount can take off without a refund.</summary>
    public static decimal Outstanding(Invoice i) => Math.Max(0, i.TotalAmount - i.InsurerAmount - i.PaidAmount);

    public static string? CannotDiscount(Invoice i) =>
        i.Status is InvoiceStatus.Cancelled or InvoiceStatus.Draft ? Tr.T("Only issued, unpaid invoices can be discounted.")
        : Outstanding(i) <= 0 ? Tr.T("Nothing is left to pay on this invoice.")
        : null;

    public static void Apply(Invoice invoice, InvoiceDiscount d)
    {
        invoice.TotalAmount -= d.Amount;
        invoice.DiscountAmount += d.Amount;
        // Same rule as payments and credit notes: an insurer's share counts once the insurer actually pays.
        invoice.Status = invoice.PaidAmount >= invoice.TotalAmount ? InvoiceStatus.Paid
            : invoice.PaidAmount > 0 ? InvoiceStatus.PartiallyPaid
            : InvoiceStatus.Unpaid;
    }

    public static IQueryable<InvoiceDiscountDto> Project(IHrmsDbContext db, IQueryable<InvoiceDiscount> q) =>
        q.Select(d => new InvoiceDiscountDto(
            d.Id, d.InvoiceId, d.Invoice.InvoiceNumber,
            db.Patients.Where(p => p.Id == d.Invoice.PatientId).Select(p => p.FullName).FirstOrDefault() ?? "",
            d.Invoice.TotalAmount, d.Kind, d.Value, d.Amount, d.Percent, d.Reason, d.Status,
            d.RequestedAt, d.RequestedByName, d.DecidedAt, d.DecidedByName, d.DecisionNote));
}

// ───────────────────────────── request ─────────────────────────────

public sealed record RequestInvoiceDiscountCommand(int InvoiceId, DiscountKind Kind, decimal Value, string Reason) : IRequest<InvoiceDiscountDto>;

public sealed class RequestInvoiceDiscountCommandValidator : AbstractValidator<RequestInvoiceDiscountCommand>
{
    public RequestInvoiceDiscountCommandValidator()
    {
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Value).GreaterThan(0);
        RuleFor(x => x.Value).LessThanOrEqualTo(100).When(x => x.Kind == DiscountKind.Percent)
            .WithMessage("A percentage discount cannot be above 100%.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Write the reason for the discount.").MaximumLength(500);
    }
}

public sealed class RequestInvoiceDiscountCommandHandler : IRequestHandler<RequestInvoiceDiscountCommand, InvoiceDiscountDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public RequestInvoiceDiscountCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<InvoiceDiscountDto> Handle(RequestInvoiceDiscountCommand r, CancellationToken ct)
    {
        var invoice = await _db.Invoices.FirstOrDefaultAsync(i => i.Id == r.InvoiceId, ct)
                      ?? throw new NotFoundException("Invoice not found.");
        if (DiscountPolicy.CannotDiscount(invoice) is string why) throw new InvalidOperationException(why);
        if (await _db.InstallmentPlans.AnyAsync(p => p.InvoiceId == invoice.Id && p.Status == InstallmentPlanStatus.Active, ct))
            throw new InvalidOperationException(Tr.T("The invoice has an active installment plan; cancel the plan before giving a discount."));
        if (await _db.InvoiceDiscounts.AnyAsync(d => d.InvoiceId == invoice.Id && d.Status == DiscountStatus.Pending, ct))
            throw new InvalidOperationException(Tr.T("A discount on this invoice is already waiting for approval."));

        var amount = r.Kind == DiscountKind.Percent
            ? Math.Round(invoice.TotalAmount * r.Value / 100m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(r.Value, 2, MidpointRounding.AwayFromZero);
        var outstanding = DiscountPolicy.Outstanding(invoice);
        if (amount <= 0) throw new InvalidOperationException(Tr.T("The discount is too small."));
        if (amount > outstanding)
            throw new InvalidOperationException(Tr.F("The discount ({0}) is larger than what the patient still owes ({1}). Use a credit note for paid amounts.",
                amount.ToString("0.00"), outstanding.ToString("0.00")));

        var hospitalId = await _db.Patients.Where(p => p.Id == invoice.PatientId).Select(p => p.HospitalId).FirstOrDefaultAsync(ct);
        var limit = await DiscountPolicy.LimitAsync(_db, _user, hospitalId, ct);
        var percent = invoice.TotalAmount > 0 ? Math.Round(amount / invoice.TotalAmount * 100m, 2) : 100m;

        var now = _clock.UtcNow;
        var d = new InvoiceDiscount
        {
            InvoiceId = invoice.Id, Kind = r.Kind, Value = r.Value, Amount = amount, Percent = percent, Reason = r.Reason.Trim(),
            RequestedAt = now, RequestedByUserId = _user.UserId, RequestedByName = _user.UserName,
        };
        if (limit is null || percent <= limit)
        {
            d.Status = DiscountStatus.Approved;
            d.DecidedAt = now;
            d.DecidedByUserId = _user.UserId;
            d.DecidedByName = _user.UserName;
            d.DecisionNote = limit is null ? null : Tr.F("Within the {0}% limit.", limit.Value.ToString("0.##"));
            DiscountPolicy.Apply(invoice, d);
        }
        _db.InvoiceDiscounts.Add(d);
        await _db.SaveChangesAsync(ct);
        return await DiscountPolicy.Project(_db, _db.InvoiceDiscounts.AsNoTracking().Where(x => x.Id == d.Id)).SingleAsync(ct);
    }
}

// ───────────────────────────── decide ─────────────────────────────

public sealed record DecideInvoiceDiscountCommand(int DiscountId, bool Approve, string? Note) : IRequest<InvoiceDiscountDto>;

public sealed class DecideInvoiceDiscountCommandValidator : AbstractValidator<DecideInvoiceDiscountCommand>
{
    public DecideInvoiceDiscountCommandValidator()
    {
        RuleFor(x => x.DiscountId).GreaterThan(0);
        RuleFor(x => x.Note).NotEmpty().When(x => !x.Approve).WithMessage("Write why the discount is rejected.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class DecideInvoiceDiscountCommandHandler : IRequestHandler<DecideInvoiceDiscountCommand, InvoiceDiscountDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public DecideInvoiceDiscountCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<InvoiceDiscountDto> Handle(DecideInvoiceDiscountCommand r, CancellationToken ct)
    {
        if (!DiscountPolicy.CanApprove(_user)) throw new ForbiddenAccessException("Only a manager or an administrator approves discounts.");
        var d = await _db.InvoiceDiscounts.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == r.DiscountId, ct)
                ?? throw new NotFoundException("Discount not found.");
        if (d.Status != DiscountStatus.Pending) throw new InvalidOperationException(Tr.T("This discount was already decided."));

        if (r.Approve)
        {
            // The invoice may have been paid in the meantime: the discount must still fit what is owed.
            if (DiscountPolicy.CannotDiscount(d.Invoice) is string why) throw new InvalidOperationException(why);
            if (await _db.InstallmentPlans.AnyAsync(p => p.InvoiceId == d.InvoiceId && p.Status == InstallmentPlanStatus.Active, ct))
                throw new InvalidOperationException(Tr.T("The invoice has an active installment plan; cancel the plan before giving a discount."));
            var outstanding = DiscountPolicy.Outstanding(d.Invoice);
            if (d.Amount > outstanding)
                throw new InvalidOperationException(Tr.F("The discount ({0}) is larger than what the patient still owes ({1}). Use a credit note for paid amounts.",
                    d.Amount.ToString("0.00"), outstanding.ToString("0.00")));
            DiscountPolicy.Apply(d.Invoice, d);
        }
        d.Status = r.Approve ? DiscountStatus.Approved : DiscountStatus.Rejected;
        d.DecidedAt = _clock.UtcNow;
        d.DecidedByUserId = _user.UserId;
        d.DecidedByName = _user.UserName;
        d.DecisionNote = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await _db.SaveChangesAsync(ct);
        return await DiscountPolicy.Project(_db, _db.InvoiceDiscounts.AsNoTracking().Where(x => x.Id == d.Id)).SingleAsync(ct);
    }
}

// ───────────────────────────── queries ─────────────────────────────

public sealed record GetInvoiceDiscountsQuery(int InvoiceId) : IRequest<IReadOnlyList<InvoiceDiscountDto>>;

public sealed class GetInvoiceDiscountsQueryHandler : IRequestHandler<GetInvoiceDiscountsQuery, IReadOnlyList<InvoiceDiscountDto>>
{
    private readonly IHrmsDbContext _db;
    public GetInvoiceDiscountsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<InvoiceDiscountDto>> Handle(GetInvoiceDiscountsQuery r, CancellationToken ct) =>
        await DiscountPolicy.Project(_db, _db.InvoiceDiscounts.AsNoTracking().Where(d => d.InvoiceId == r.InvoiceId).OrderByDescending(d => d.RequestedAt))
            .ToListAsync(ct);
}

/// <summary>Discounts waiting for a decision (and, optionally, the recently decided ones).</summary>
public sealed record GetDiscountRequestsQuery(bool PendingOnly = true) : IRequest<IReadOnlyList<InvoiceDiscountDto>>;

public sealed class GetDiscountRequestsQueryHandler : IRequestHandler<GetDiscountRequestsQuery, IReadOnlyList<InvoiceDiscountDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public GetDiscountRequestsQueryHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<IReadOnlyList<InvoiceDiscountDto>> Handle(GetDiscountRequestsQuery r, CancellationToken ct)
    {
        var since = _clock.UtcNow.AddDays(-30);
        var q = _db.InvoiceDiscounts.AsNoTracking()
            .Where(d => d.Status == DiscountStatus.Pending || (!r.PendingOnly && d.RequestedAt >= since));
        return await DiscountPolicy.Project(_db, q.OrderBy(d => d.Status).ThenByDescending(d => d.RequestedAt).Take(300)).ToListAsync(ct);
    }
}

public sealed record GetMyDiscountLimitQuery(int? InvoiceId = null) : IRequest<DiscountLimitDto>;

public sealed class GetMyDiscountLimitQueryHandler : IRequestHandler<GetMyDiscountLimitQuery, DiscountLimitDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public GetMyDiscountLimitQueryHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<DiscountLimitDto> Handle(GetMyDiscountLimitQuery r, CancellationToken ct)
    {
        var hospitalId = r.InvoiceId is int id
            ? await _db.Invoices.Where(i => i.Id == id).Select(i => _db.Patients.Where(p => p.Id == i.PatientId).Select(p => p.HospitalId).FirstOrDefault()).FirstOrDefaultAsync(ct)
            : _user.HospitalId;
        return new DiscountLimitDto(await DiscountPolicy.LimitAsync(_db, _user, hospitalId, ct), DiscountPolicy.CanApprove(_user));
    }
}
