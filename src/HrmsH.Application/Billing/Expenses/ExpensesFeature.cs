using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Expenses;

// ───────────────────────────── categories ─────────────────────────────

public sealed record ExpenseCategoryDto(int Id, string Name, string? AccountCode, bool IsActive);

public sealed record GetExpenseCategoriesQuery(bool ActiveOnly = false) : IRequest<IReadOnlyList<ExpenseCategoryDto>>;

public sealed class GetExpenseCategoriesQueryHandler : IRequestHandler<GetExpenseCategoriesQuery, IReadOnlyList<ExpenseCategoryDto>>
{
    private readonly IHrmsDbContext _db;
    public GetExpenseCategoriesQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<ExpenseCategoryDto>> Handle(GetExpenseCategoriesQuery r, CancellationToken ct)
    {
        var q = _db.ExpenseCategories.AsNoTracking();
        if (r.ActiveOnly) q = q.Where(c => c.IsActive);
        return await q.OrderBy(c => c.Name).Select(c => new ExpenseCategoryDto(c.Id, c.Name, c.AccountCode, c.IsActive)).ToListAsync(ct);
    }
}

/// <summary>Gives a hospital without categories a sensible starting list (idempotent).</summary>
public sealed record EnsureDefaultExpenseCategoriesCommand : IRequest<int>;

public sealed class EnsureDefaultExpenseCategoriesCommandHandler : IRequestHandler<EnsureDefaultExpenseCategoriesCommand, int>
{
    public static readonly string[] Defaults =
        ["Rent", "Salaries", "Utilities", "Medical supplies", "Maintenance", "Equipment", "Taxes and fees", "Other"];

    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public EnsureDefaultExpenseCategoriesCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<int> Handle(EnsureDefaultExpenseCategoriesCommand r, CancellationToken ct)
    {
        if (_user.HospitalId is null || await _db.ExpenseCategories.AnyAsync(ct)) return 0;
        foreach (var name in Defaults)
            _db.ExpenseCategories.Add(new ExpenseCategory { HospitalId = _user.HospitalId, Name = Tr.T(name) });
        await _db.SaveChangesAsync(ct);
        return Defaults.Length;
    }
}

public sealed record UpsertExpenseCategoryCommand(int? Id, string Name, string? AccountCode, bool IsActive = true) : IRequest<int>;

public sealed class UpsertExpenseCategoryCommandValidator : AbstractValidator<UpsertExpenseCategoryCommand>
{
    public UpsertExpenseCategoryCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).When(x => x.Id.HasValue);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.AccountCode).MaximumLength(30);
    }
}

public sealed class UpsertExpenseCategoryCommandHandler : IRequestHandler<UpsertExpenseCategoryCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public UpsertExpenseCategoryCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<int> Handle(UpsertExpenseCategoryCommand r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await _db.ExpenseCategories.AnyAsync(c => c.Name == name && c.Id != (r.Id ?? 0), ct))
            throw new InvalidOperationException(Tr.T("A category with this name already exists."));
        ExpenseCategory c;
        if (r.Id is int id)
            c = await _db.ExpenseCategories.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Category not found.");
        else
        {
            if (_user.HospitalId is null) throw new InvalidOperationException(Tr.T("Choose a hospital first."));
            c = new ExpenseCategory { HospitalId = _user.HospitalId };
            _db.ExpenseCategories.Add(c);
        }
        c.Name = name;
        c.AccountCode = string.IsNullOrWhiteSpace(r.AccountCode) ? null : r.AccountCode.Trim();
        c.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return c.Id;
    }
}

// ───────────────────────────── expenses ─────────────────────────────

public sealed record ExpenseDto(
    int Id, int? FacilityId, int CategoryId, string CategoryName, int? SupplierId, string? SupplierName, string? PayeeName,
    DateTime ExpenseDate, string Description, decimal Amount, string? DocumentNumber, DateTime? DueDate,
    DateTime? PaidAt, string? PaymentMethod, string? PaymentReference, bool PaidFromTill, string? RecordedByName, string? Notes, bool Locked);

public sealed record ExpenseListDto(IReadOnlyList<ExpenseDto> Items, int TotalCount, decimal Total, decimal Paid, decimal Unpaid,
    IReadOnlyList<ExpenseCategoryTotalDto> ByCategory);

public sealed record ExpenseCategoryTotalDto(string Category, decimal Amount, int Count);

internal static class ExpenseData
{
    public static IQueryable<ExpenseDto> Project(IHrmsDbContext db, IQueryable<Expense> q) =>
        q.Select(e => new ExpenseDto(
            e.Id, e.FacilityId, e.CategoryId, e.Category.Name, e.SupplierId,
            db.Suppliers.Where(s => s.Id == e.SupplierId).Select(s => s.Name).FirstOrDefault(), e.PayeeName,
            e.ExpenseDate, e.Description, e.Amount, e.DocumentNumber, e.DueDate,
            e.PaidAt, e.PaymentMethod, e.PaymentReference, e.CashRegisterSessionId != null, e.RecordedByName, e.Notes, false));

    public static ExpenseDto WithLock(ExpenseDto d, TimeZoneInfo tz, IReadOnlyCollection<DateOnly> closedDays) =>
        d with { Locked = closedDays.Contains(LocalDay(d.ExpenseDate, tz)) };

    public static DateOnly LocalDay(DateTime utc, TimeZoneInfo tz) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz));

    public static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

    /// <summary>Refuses changes on a day that finance already closed (for the expense's facility, or hospital-wide).</summary>
    public static async Task EnsureOpenDayAsync(IHrmsDbContext db, DateTime expenseDateUtc, int? facilityId, TimeZoneInfo tz, CancellationToken ct)
    {
        var day = LocalDay(expenseDateUtc, tz);
        if (await db.DailyClosings.AnyAsync(c => c.BusinessDate == day && (c.FacilityId == null || c.FacilityId == facilityId), ct))
            throw new InvalidOperationException(Tr.F("The day {0} is closed; expenses of that day can no longer be changed.", day.ToString("dd.MM.yyyy")));
    }
}

public sealed record GetExpensesQuery(
    DateTime? From = null, DateTime? To = null, int? CategoryId = null, bool? Paid = null, string? Search = null, int Page = 1, int PageSize = 50)
    : IRequest<ExpenseListDto>;

public sealed class GetExpensesQueryHandler : IRequestHandler<GetExpensesQuery, ExpenseListDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public GetExpensesQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock) { _db = db; _facility = facility; _clock = clock; }

    public async Task<ExpenseListDto> Handle(GetExpensesQuery r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var q = _db.Expenses.AsNoTracking();
        if (_facility.ActiveFacilityId is int f) q = q.Where(e => e.FacilityId == null || e.FacilityId == f);
        if (r.From is DateTime from) { var u = DailyCloseMath.LocalDayStartUtc(from, tz); q = q.Where(e => e.ExpenseDate >= u); }
        if (r.To is DateTime to) { var u = DailyCloseMath.LocalDayStartUtc(to, tz).AddDays(1); q = q.Where(e => e.ExpenseDate < u); }
        if (r.CategoryId is int c) q = q.Where(e => e.CategoryId == c);
        if (r.Paid is bool paid) q = paid ? q.Where(e => e.PaidAt != null) : q.Where(e => e.PaidAt == null);
        if (!string.IsNullOrWhiteSpace(r.Search))
        {
            var s = r.Search.Trim();
            q = q.Where(e => e.Description.Contains(s) || (e.PayeeName != null && e.PayeeName.Contains(s)) || (e.DocumentNumber != null && e.DocumentNumber.Contains(s)));
        }

        var totals = await q.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(), Total = g.Sum(e => e.Amount), Paid = g.Where(e => e.PaidAt != null).Sum(e => (decimal?)e.Amount) ?? 0m
        }).FirstOrDefaultAsync(ct);
        var byCategory = (await q.GroupBy(e => e.Category.Name)
            .Select(g => new ExpenseCategoryTotalDto(g.Key, g.Sum(e => e.Amount), g.Count()))
            .ToListAsync(ct)).OrderByDescending(x => x.Amount).ToList();

        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 200);
        var closed = await _db.DailyClosings.AsNoTracking().Select(x => x.BusinessDate).Distinct().ToListAsync(ct);
        var items = await ExpenseData.Project(_db, q.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id).Skip((page - 1) * size).Take(size))
            .ToListAsync(ct);

        return new ExpenseListDto(items.Select(i => ExpenseData.WithLock(i, tz, closed)).ToList(), totals?.Count ?? 0,
            totals?.Total ?? 0, totals?.Paid ?? 0, (totals?.Total ?? 0) - (totals?.Paid ?? 0), byCategory);
    }
}

/// <param name="PayNow">Record the payment at once (cash from the till is linked to the user's open cash register shift).</param>
public sealed record SaveExpenseCommand(
    int? Id, int CategoryId, DateTime ExpenseDate, string Description, decimal Amount,
    int? SupplierId = null, string? PayeeName = null, string? DocumentNumber = null, DateTime? DueDate = null, string? Notes = null,
    bool PayNow = false, string? PaymentMethod = null, string? PaymentReference = null)
    : IRequest<ExpenseDto>;

public sealed class SaveExpenseCommandValidator : AbstractValidator<SaveExpenseCommand>
{
    public SaveExpenseCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).When(x => x.Id.HasValue);
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Choose a category.");
        RuleFor(x => x.ExpenseDate).NotEmpty();
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Amount).GreaterThan(0).LessThan(100_000_000);
        RuleFor(x => x.SupplierId).GreaterThan(0).When(x => x.SupplierId.HasValue);
        RuleFor(x => x.PayeeName).MaximumLength(200);
        RuleFor(x => x.DocumentNumber).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.PaymentMethod).MaximumLength(50);
        RuleFor(x => x.PaymentReference).MaximumLength(100);
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.ExpenseDate.Date).When(x => x.DueDate.HasValue)
            .WithMessage("The due date cannot be before the expense date.");
    }
}

public sealed class SaveExpenseCommandHandler : IRequestHandler<SaveExpenseCommand, ExpenseDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public SaveExpenseCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<ExpenseDto> Handle(SaveExpenseCommand r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var date = ExpenseData.Utc(r.ExpenseDate);
        if (date > _clock.UtcNow.AddDays(1)) throw new InvalidOperationException(Tr.T("An expense cannot be dated in the future."));
        if (!await _db.ExpenseCategories.AnyAsync(c => c.Id == r.CategoryId && c.IsActive, ct)) throw new NotFoundException("Category not found.");
        if (r.SupplierId is int sid && !await _db.Suppliers.AnyAsync(s => s.Id == sid, ct)) throw new NotFoundException("Supplier not found.");

        Expense e;
        if (r.Id is int id)
        {
            e = await _db.Expenses.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Expense not found.");
            await ExpenseData.EnsureOpenDayAsync(_db, e.ExpenseDate, e.FacilityId, tz, ct);
            if (e.CashRegisterSessionId is not null && e.Amount != r.Amount)
                throw new InvalidOperationException(Tr.T("This expense was paid from the till; its amount can no longer change."));
        }
        else
        {
            if (_user.HospitalId is null) throw new InvalidOperationException(Tr.T("Choose a hospital first."));
            e = new Expense { HospitalId = _user.HospitalId, FacilityId = _facility.ActiveFacilityId, RecordedByName = _user.UserName };
            _db.Expenses.Add(e);
        }
        await ExpenseData.EnsureOpenDayAsync(_db, date, e.FacilityId, tz, ct);

        e.CategoryId = r.CategoryId;
        e.ExpenseDate = date;
        e.Description = r.Description.Trim();
        e.Amount = Math.Round(r.Amount, 2);
        e.SupplierId = r.SupplierId;
        e.PayeeName = Clean(r.PayeeName);
        e.DocumentNumber = Clean(r.DocumentNumber);
        e.DueDate = r.DueDate is DateTime due ? ExpenseData.Utc(due) : null;
        e.Notes = Clean(r.Notes);

        if (r.PayNow && e.PaidAt is null)
            await ExpensePayment.PayAsync(_db, _user, _clock, e, r.PaymentMethod, r.PaymentReference, ct);

        await _db.SaveChangesAsync(ct);
        var closed = await _db.DailyClosings.AsNoTracking().Select(x => x.BusinessDate).Distinct().ToListAsync(ct);
        var dto = await ExpenseData.Project(_db, _db.Expenses.AsNoTracking().Where(x => x.Id == e.Id)).SingleAsync(ct);
        return ExpenseData.WithLock(dto, tz, closed);
    }
}

internal static class ExpensePayment
{
    public static async Task PayAsync(IHrmsDbContext db, ICurrentUserService user, IDateTime clock, Expense e, string? method, string? reference, CancellationToken ct)
    {
        var m = string.IsNullOrWhiteSpace(method) ? CashRegisterCalculator.CashMethod : method.Trim();
        e.PaidAt = clock.UtcNow;
        e.PaymentMethod = m;
        e.PaymentReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        // Cash paid out of the till belongs to the cashier's open shift, so the shift's expected cash goes down.
        e.CashRegisterSessionId = CashRegisterCalculator.IsCash(m) ? await CashRegisterCalculator.FindOpenSessionIdAsync(db, user.UserId, ct) : null;
    }
}

public sealed record PayExpenseCommand(int Id, string? PaymentMethod, string? PaymentReference) : IRequest<Unit>;

public sealed class PayExpenseCommandValidator : AbstractValidator<PayExpenseCommand>
{
    public PayExpenseCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.PaymentMethod).MaximumLength(50);
        RuleFor(x => x.PaymentReference).MaximumLength(100);
    }
}

public sealed class PayExpenseCommandHandler : IRequestHandler<PayExpenseCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public PayExpenseCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<Unit> Handle(PayExpenseCommand r, CancellationToken ct)
    {
        var e = await _db.Expenses.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("Expense not found.");
        if (e.PaidAt is not null) throw new InvalidOperationException(Tr.T("This expense is already paid."));
        await ExpensePayment.PayAsync(_db, _user, _clock, e, r.PaymentMethod, r.PaymentReference, ct);
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record DeleteExpenseCommand(int Id) : IRequest<Unit>;

public sealed class DeleteExpenseCommandHandler : IRequestHandler<DeleteExpenseCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public DeleteExpenseCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<Unit> Handle(DeleteExpenseCommand r, CancellationToken ct)
    {
        var e = await _db.Expenses.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("Expense not found.");
        await ExpenseData.EnsureOpenDayAsync(_db, e.ExpenseDate, e.FacilityId, _clock.LocalTimeZone, ct);
        if (e.CashRegisterSessionId is int sid &&
            await _db.CashRegisterSessions.AnyAsync(s => s.Id == sid && s.Status == Domain.Billing.CashRegisterSessionStatus.Closed, ct))
            throw new InvalidOperationException(Tr.T("This expense was paid in a closed cash register shift and cannot be deleted."));
        e.IsDeleted = true;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
