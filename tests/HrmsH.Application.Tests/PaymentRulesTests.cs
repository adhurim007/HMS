using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Installments.Commands;
using HrmsH.Application.Billing.Payments;
using HrmsH.Application.Billing.Payments.Commands;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PaymentRulesTests
{
    private static AddPaymentCommandHandler Pay(TestDb t) => new(t.Db, t.Facility, t.User, t.Clock);
    private static ReversePaymentCommandHandler Reverse(TestDb t) => new(t.Db, t.User, t.Clock);
    private static AddPaymentCommand Cmd(int invoiceId, decimal amount, string method = "Card", DateTime? date = null) => new(null, invoiceId, amount, method, "ref", date);

    private static async Task<Invoice> InvoiceAsync(TestDb t, decimal total = 100m)
    {
        var invoice = await t.AddInvoiceAsync((await t.AddPatientAsync()).Id, total);
        invoice.InvoiceDate = t.Clock.UtcNow.AddDays(-10);
        invoice.Status = InvoiceStatus.Unpaid;
        await t.Db.SaveChangesAsync();
        return invoice;
    }

    private static async Task<InstallmentPlan> PlanAsync(TestDb t, Invoice invoice, params decimal[] amounts)
    {
        var plan = new InstallmentPlan { InvoiceId = invoice.Id, PatientId = invoice.PatientId, TotalAmount = amounts.Sum() };
        for (var i = 0; i < amounts.Length; i++)
            plan.Items.Add(new InstallmentItem { Amount = amounts[i], DueDate = t.Clock.UtcNow.Date.AddMonths(i) });
        t.Db.InstallmentPlans.Add(plan);
        await t.Db.SaveChangesAsync();
        return plan;
    }

    [Fact]
    public async Task Cash_needs_an_open_shift_but_card_does_not()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Pay(t).Handle(Cmd(invoice.Id, 10, "Cash"), default));
        Assert.Equal(0, await t.Db.Payments.CountAsync());
        await Pay(t).Handle(Cmd(invoice.Id, 10), default);
        var shift = await t.OpenShiftAsync();
        await Pay(t).Handle(Cmd(invoice.Id, 10, "cash"), default);
        Assert.Equal(shift.Id, (await t.Db.Payments.SingleAsync(p => p.Method == "Cash")).CashRegisterSessionId);
    }

    [Fact]
    public async Task Closed_days_future_days_and_days_before_the_invoice_take_no_payment()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t);
        var yesterday = DateTime.SpecifyKind(t.Clock.UtcNow.Date.AddDays(-1), DateTimeKind.Unspecified);
        t.Db.DailyClosings.Add(new DailyClosing { HospitalId = 1, BusinessDate = DateOnly.FromDateTime(yesterday), ClosedAt = t.Clock.UtcNow });
        await t.Db.SaveChangesAsync();

        foreach (var day in new[] { yesterday, yesterday.AddDays(3), yesterday.AddDays(-30) })
            await Assert.ThrowsAsync<InvalidOperationException>(() => Pay(t).Handle(Cmd(invoice.Id, 10, date: day), default));

        var today = await Pay(t).Handle(Cmd(invoice.Id, 10, date: yesterday.AddDays(1)), default);
        Assert.Equal(t.Clock.UtcNow, today.PaymentDate);                       // the real time, not midnight
        var earlier = await Pay(t).Handle(Cmd(invoice.Id, 10, date: yesterday.AddDays(-1)), default);
        Assert.Equal(yesterday.AddDays(-1).AddHours(12), earlier.PaymentDate);
    }

    [Fact]
    public void Only_patient_methods_and_a_bank_transfer_needs_its_reference()
    {
        var v = new AddPaymentCommandValidator();
        Assert.False(v.Validate(new AddPaymentCommand(null, 1, 5, "Insurance", null, null)).IsValid);
        Assert.False(v.Validate(new AddPaymentCommand(null, 1, 5, "Bank Transfer", " ", null)).IsValid);
        Assert.True(v.Validate(new AddPaymentCommand(null, 1, 5, "Bank Transfer", "TR-1", null)).IsValid);
        Assert.False(v.Validate(new AddPaymentCommand(null, 1, 5.001m, "Cash", null, null)).IsValid);
    }

    [Fact]
    public async Task Draft_invoices_take_no_payment()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t);
        invoice.Status = InvoiceStatus.Draft;
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Pay(t).Handle(Cmd(invoice.Id, 10), default));
    }

    [Fact]
    public async Task Ordinary_payments_settle_the_oldest_installments_and_a_reversal_reopens_them()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Finance);
        var invoice = await InvoiceAsync(t);
        var plan = await PlanAsync(t, invoice, 40, 30, 30);
        t.Clock.UtcNow = t.Clock.UtcNow.AddMinutes(5);

        var first = await Pay(t).Handle(Cmd(invoice.Id, 50), default);
        Assert.Equal([40m, 10m, 0m], plan.Items.OrderBy(i => i.DueDate).Select(i => i.PaidAmount));
        await Pay(t).Handle(Cmd(invoice.Id, 50), default);
        Assert.Equal(InstallmentPlanStatus.Completed, plan.Status);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);

        await Reverse(t).Handle(new ReversePaymentCommand(first.Id, "Wrong patient"), default);
        Assert.Equal([40m, 10m, 0m], plan.Items.OrderBy(i => i.DueDate).Select(i => i.PaidAmount));
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal(50m, invoice.PaidAmount);
        Assert.Equal(InvoiceStatus.PartiallyPaid, invoice.Status);
    }

    [Fact]
    public async Task Reversing_a_payment_taken_before_the_plan_leaves_the_installments_alone()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Finance);
        var invoice = await InvoiceAsync(t);
        var before = await Pay(t).Handle(Cmd(invoice.Id, 40), default);
        t.Clock.UtcNow = t.Clock.UtcNow.AddMinutes(5);
        var plan = await PlanAsync(t, invoice, 30, 30);
        t.Clock.UtcNow = t.Clock.UtcNow.AddMinutes(5);
        await Pay(t).Handle(Cmd(invoice.Id, 30), default);
        await Reverse(t).Handle(new ReversePaymentCommand(before.Id, "Mistake"), default);
        Assert.Equal(30m, plan.Items.Sum(i => i.PaidAmount));
        Assert.Equal(30m, invoice.PaidAmount);
    }

    [Fact]
    public async Task A_payment_is_reversed_once_and_only_by_its_cashier_or_finance()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t);
        var card = await Pay(t).Handle(Cmd(invoice.Id, 20), default);             // taken outside any shift
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => Reverse(t).Handle(new ReversePaymentCommand(card.Id, "x"), default));

        var shift = await t.OpenShiftAsync();
        var cash = await Pay(t).Handle(Cmd(invoice.Id, 30, "Cash"), default);
        var back = await Reverse(t).Handle(new ReversePaymentCommand(cash.Id, "Typed twice"), default);
        Assert.Equal(-30m, back.Amount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reverse(t).Handle(new ReversePaymentCommand(cash.Id, "x"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reverse(t).Handle(new ReversePaymentCommand(back.Id, "x"), default));

        var dto = await CashRegisterCalculator.BuildDtoAsync(t.Db, shift, true, default);
        Assert.Equal(0m, dto.CashCollected);
        var view = await new GetInvoicePaymentsQueryHandler(t.Db, t.User).Handle(new GetInvoicePaymentsQuery(invoice.Id), default);
        Assert.Equal(80m, view.Outstanding);
        Assert.True(view.HasOpenShift);
        Assert.True(view.Payments.Single(p => p.Id == cash.Id).IsReversed);
        Assert.All(view.Payments, p => Assert.False(p.CanReverse));
    }

    [Fact]
    public async Task A_cancelled_plan_takes_no_installment_and_stays_cancelled()
    {
        using var t = new TestDb();
        var invoice = await InvoiceAsync(t);
        var plan = await PlanAsync(t, invoice, 50, 50);
        var cancel = new CancelInstallmentPlanCommandHandler(t.Db, t.User);
        await cancel.Handle(new CancelInstallmentPlanCommand(plan.Id, "Pays at once"), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => cancel.Handle(new CancelInstallmentPlanCommand(plan.Id, "again"), default));

        var pay = new AddInstallmentPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => pay.Handle(new AddInstallmentPaymentCommand(null, plan.Items.First().Id, 50, "Card", null, null), default));
        await Pay(t).Handle(Cmd(invoice.Id, 100), default);
        Assert.Equal(InstallmentPlanStatus.Cancelled, plan.Status);
        Assert.Equal(0m, plan.Items.Sum(i => i.PaidAmount));
    }

    [Fact]
    public async Task Paying_the_invoice_marks_its_laboratory_order_paid_and_the_reversal_unmarks_it()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Finance);
        var invoice = await InvoiceAsync(t, 25m);
        var order = new LaboratoryOrder { PatientId = invoice.PatientId, OrderedAt = t.Clock.UtcNow };
        order.Items.Add(new LaboratoryOrderItem { Price = 25m, IsBilled = true, DiagnosticTest = new DiagnosticTest { Code = "CBC", Name = "CBC" } });
        t.Db.LaboratoryOrders.Add(order);
        await t.Db.SaveChangesAsync();
        t.Db.InvoiceItems.Add(new InvoiceItem { InvoiceId = invoice.Id, LaboratoryOrderItemId = order.Items.First().Id, Description = "CBC", UnitPrice = 25, Quantity = 1, LineTotal = 25 });
        await t.Db.SaveChangesAsync();

        await Pay(t).Handle(Cmd(invoice.Id, 10), default);
        Assert.False(order.IsPaid);
        var rest = await Pay(t).Handle(Cmd(invoice.Id, 15), default);
        Assert.True(order.IsPaid);
        Assert.Equal(LaboratoryOrderStatus.Paid, order.Status);
        await Reverse(t).Handle(new ReversePaymentCommand(rest.Id, "Mistake"), default);
        Assert.False(order.IsPaid);
        Assert.Equal(LaboratoryOrderStatus.Ordered, order.Status);
    }

    [Fact]
    public async Task Closing_a_shift_with_a_difference_needs_an_explanation()
    {
        using var t = new TestDb();
        var shift = await t.OpenShiftAsync();
        var close = new CloseCashRegisterSessionCommandHandler(t.Db, t.User, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => close.Handle(new CloseCashRegisterSessionCommand(shift.Id, 5, " "), default));
        Assert.Equal(5m, (await close.Handle(new CloseCashRegisterSessionCommand(shift.Id, 5, "Found"), default)).Difference);
    }
}
