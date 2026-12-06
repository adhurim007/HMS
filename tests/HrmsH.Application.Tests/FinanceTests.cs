using System.Text;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Discounts;
using HrmsH.Application.Billing.Expenses;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Organization;
using Xunit;

namespace HrmsH.Application.Tests;

public class FinanceTests
{
    private static async Task<Invoice> InvoiceAsync(TestDb t, decimal total, decimal paid = 0)
    {
        if (!t.Db.Hospitals.Any()) t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Spitali", DiscountLimitStaffPercent = 10, DiscountLimitFinancePercent = 25 });
        await t.Db.SaveChangesAsync();
        var p = await t.AddPatientAsync();
        var i = await t.AddInvoiceAsync(p.Id, total);
        i.InvoiceDate = t.Clock.UtcNow;
        i.PaidAmount = paid;
        i.Status = paid > 0 ? InvoiceStatus.PartiallyPaid : InvoiceStatus.Unpaid;
        await t.Db.SaveChangesAsync();
        return i;
    }

    private static FakeCurrentUser As(string role, int id = 5) { var u = new FakeCurrentUser { UserId = id, UserName = role.ToLowerInvariant() + "@test", HospitalId = 1 }; u.Roles.Add(role); return u; }

    [Fact]
    public async Task A_discount_within_the_role_limit_applies_at_once()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, 200m, paid: 50m);
        var d = await new RequestInvoiceDiscountCommandHandler(t.Db, As(SystemRoles.Reception), t.Clock)
            .Handle(new RequestInvoiceDiscountCommand(invoice.Id, DiscountKind.Percent, 10, "Pensionist"), default);

        Assert.Equal(DiscountStatus.Approved, d.Status);
        Assert.Equal(20m, d.Amount);
        Assert.Equal(180m, invoice.TotalAmount);
        Assert.Equal(20m, invoice.DiscountAmount);
        Assert.Equal(InvoiceStatus.PartiallyPaid, invoice.Status);
    }

    [Fact]
    public async Task Above_the_limit_a_manager_decides_and_the_discount_never_exceeds_what_is_owed()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t, 100m);
        var finance = As(SystemRoles.Finance);

        var d = await new RequestInvoiceDiscountCommandHandler(t.Db, finance, t.Clock)
            .Handle(new RequestInvoiceDiscountCommand(invoice.Id, DiscountKind.Amount, 30, "Rast social"), default);
        Assert.Equal(DiscountStatus.Pending, d.Status);    // 30% > finance limit 25%
        Assert.Equal(100m, invoice.TotalAmount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new RequestInvoiceDiscountCommandHandler(t.Db, finance, t.Clock)
            .Handle(new RequestInvoiceDiscountCommand(invoice.Id, DiscountKind.Amount, 5, "Dyfish"), default));   // one pending at a time

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new DecideInvoiceDiscountCommandHandler(t.Db, finance, t.Clock)
            .Handle(new DecideInvoiceDiscountCommand(d.Id, true, null), default));

        // Meanwhile the patient paid 80: only 20 is owed, so the 30 discount can no longer be approved.
        invoice.PaidAmount = 80m;
        await t.Db.SaveChangesAsync();
        var manager = As(SystemRoles.Manager, 9);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new DecideInvoiceDiscountCommandHandler(t.Db, manager, t.Clock)
            .Handle(new DecideInvoiceDiscountCommand(d.Id, true, null), default));

        invoice.PaidAmount = 0m;
        await t.Db.SaveChangesAsync();
        var approved = await new DecideInvoiceDiscountCommandHandler(t.Db, manager, t.Clock).Handle(new DecideInvoiceDiscountCommand(d.Id, true, "OK"), default);
        Assert.Equal(DiscountStatus.Approved, approved.Status);
        Assert.Equal(70m, invoice.TotalAmount);

        Assert.False(new DecideInvoiceDiscountCommandValidator().Validate(new DecideInvoiceDiscountCommand(1, false, " ")).IsValid);
        Assert.False(new RequestInvoiceDiscountCommandValidator().Validate(new RequestInvoiceDiscountCommand(1, DiscountKind.Percent, 120, "x")).IsValid);
    }

    [Fact]
    public async Task Cash_paid_out_of_the_till_lowers_the_expected_cash()
    {
        using var t = new TestDb();
        await InvoiceAsync(t, 10m);
        var cashier = As(SystemRoles.Finance, 7);
        var session = new CashRegisterSession { OpenedByUserId = 7, OpenedByName = "finance@test", OpenedAt = t.Clock.UtcNow.AddHours(-2), OpeningBalance = 100m };
        t.Db.CashRegisterSessions.Add(session);
        await t.Db.SaveChangesAsync();
        await new EnsureDefaultExpenseCategoriesCommandHandler(t.Db, cashier).Handle(new EnsureDefaultExpenseCategoriesCommand(), default);
        var category = t.Db.ExpenseCategories.First();

        var saved = await new SaveExpenseCommandHandler(t.Db, cashier, t.Facility, t.Clock).Handle(
            new SaveExpenseCommand(null, category.Id, t.Clock.UtcNow, "Ujë për pacientët", 15m, PayeeName: "Market", PayNow: true), default);
        Assert.True(saved.PaidFromTill);
        await new SaveExpenseCommandHandler(t.Db, cashier, t.Facility, t.Clock).Handle(
            new SaveExpenseCommand(null, category.Id, t.Clock.UtcNow, "Qiraja", 900m, PayNow: true, PaymentMethod: "Transfer"), default);

        var dto = await CashRegisterCalculator.BuildDtoAsync(t.Db, session, false, default);
        Assert.Equal(15m, dto.CashPaidOut);
        Assert.Equal(85m, dto.ExpectedCash);
    }

    [Fact]
    public async Task Daily_close_sums_the_day_requires_closed_shifts_and_locks_its_expenses()
    {
        using var t = new TestDb();
        var fin = As(SystemRoles.Finance);
        var invoice = await InvoiceAsync(t, 120m);
        t.Db.Payments.AddRange(
            new Payment { InvoiceId = invoice.Id, Amount = 100m, Method = "Cash", PaymentDate = t.Clock.UtcNow },
            new Payment { InvoiceId = invoice.Id, Amount = 20m, Method = "Card", PaymentDate = t.Clock.UtcNow },
            new Payment { InvoiceId = invoice.Id, Amount = -10m, Method = "Cash", PaymentDate = t.Clock.UtcNow });
        await new EnsureDefaultExpenseCategoriesCommandHandler(t.Db, fin).Handle(new EnsureDefaultExpenseCategoriesCommand(), default);
        var cat = t.Db.ExpenseCategories.First();
        var exp = await new SaveExpenseCommandHandler(t.Db, fin, t.Facility, t.Clock).Handle(
            new SaveExpenseCommand(null, cat.Id, t.Clock.UtcNow, "Rryma", 40m, PayNow: true, PaymentMethod: "Transfer"), default);
        var session = new CashRegisterSession { OpenedByUserId = 1, OpenedByName = "x", OpenedAt = t.Clock.UtcNow.AddHours(-1), OpeningBalance = 0 };
        t.Db.CashRegisterSessions.Add(session);
        await t.Db.SaveChangesAsync();

        var day = DateOnly.FromDateTime(t.Clock.UtcNow);
        var summary = await new GetDailyCloseQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetDailyCloseQuery(day), default);
        Assert.Equal(1, summary.InvoicesCount);
        Assert.Equal(120m, summary.CollectedTotal);
        Assert.Equal(10m, summary.RefundsTotal);
        Assert.Equal(90m, summary.CashCollected);
        Assert.Equal(40m, summary.ExpensesPaidTotal);
        Assert.Equal(70m, summary.NetCashFlow);
        Assert.Equal(1, summary.CashSessionsOpen);

        var close = new CloseDayCommandHandler(t.Db, fin, t.Facility, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => close.Handle(new CloseDayCommand(day, null), default));   // shift still open
        session.Status = CashRegisterSessionStatus.Closed;
        session.ClosedAt = t.Clock.UtcNow;
        session.Difference = -2m;
        await t.Db.SaveChangesAsync();

        var closed = await close.Handle(new CloseDayCommand(day, "Në rregull"), default);
        Assert.NotNull(closed.Closing);
        Assert.Equal(-2m, closed.CashDifference);
        await Assert.ThrowsAsync<InvalidOperationException>(() => close.Handle(new CloseDayCommand(day, null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DeleteExpenseCommandHandler(t.Db, t.Clock).Handle(new DeleteExpenseCommand(exp.Id), default));

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            new ReopenDayCommandHandler(t.Db, fin, t.Facility).Handle(new ReopenDayCommand(day), default));
        await new ReopenDayCommandHandler(t.Db, As(SystemRoles.HospitalAdmin), t.Facility).Handle(new ReopenDayCommand(day), default);
        await new DeleteExpenseCommandHandler(t.Db, t.Clock).Handle(new DeleteExpenseCommand(exp.Id), default);
    }

    [Fact]
    public async Task Accounting_export_lists_every_movement_and_neutralises_formulas()
    {
        using var t = new TestDb();
        var fin = As(SystemRoles.Finance);
        var invoice = await InvoiceAsync(t, 50m);
        t.Db.Payments.Add(new Payment { InvoiceId = invoice.Id, Amount = 50m, Method = "Card", PaymentDate = t.Clock.UtcNow });
        await new EnsureDefaultExpenseCategoriesCommandHandler(t.Db, fin).Handle(new EnsureDefaultExpenseCategoriesCommand(), default);
        await new SaveExpenseCommandHandler(t.Db, fin, t.Facility, t.Clock).Handle(
            new SaveExpenseCommand(null, t.Db.ExpenseCategories.First().Id, t.Clock.UtcNow, "=HYPERLINK(\"x\");a", 12.5m), default);

        var day = DateOnly.FromDateTime(t.Clock.UtcNow);
        var file = await new GetAccountingExportQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetAccountingExportQuery(day, day), default);
        var text = Encoding.UTF8.GetString(file.Content);

        Assert.StartsWith("﻿" + "Date;Time;Type", text);
        Assert.Contains(";INVOICE;" + invoice.InvoiceNumber, text);
        Assert.Contains(";PAYMENT;", text);
        Assert.Contains(";50.00;Card;", text);
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\");a\"", text);
        Assert.Contains(";-12.50;", text);
        Assert.False(new GetAccountingExportQueryValidator().Validate(new GetAccountingExportQuery(day, day.AddDays(-1))).IsValid);
    }
}
