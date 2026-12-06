using HrmsH.Application.Billing.Fiscal;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Organization;
using Xunit;

namespace HrmsH.Application.Tests;

public class FiscalTests
{
    [Fact]
    public async Task Payments_get_one_receipt_refunds_refer_to_it_and_corrections_need_a_reason()
    {
        using var t = new TestDb();
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "K" });
        var patient = await t.AddPatientAsync("Arta");
        var invoice = await t.AddInvoiceAsync(patient.Id, 50);
        IFiscalProvider[] providers = [new ManualFiscalProvider()];
        Payment Pay(decimal amount, int minutes, int? claim = null)
        {
            var p = new Payment { InvoiceId = invoice.Id, Amount = amount, Method = "Cash", PaymentDate = t.Clock.UtcNow.AddMinutes(minutes), InsuranceClaimId = claim };
            t.Db.Payments.Add(p);
            t.Db.SaveChanges();
            return p;
        }
        var early = Pay(5, -10);
        var issue = new IssueFiscalReceiptCommandHandler(t.Db, t.User, t.Clock, providers);
        var list = new GetFiscalPaymentsQueryHandler(t.Db, t.User, t.Facility, t.Clock);

        // Off by default: nothing is asked for and nothing is recorded.
        Assert.Empty((await list.Handle(new GetFiscalPaymentsQuery(null, true), default)).Payments);
        await Assert.ThrowsAsync<InvalidOperationException>(() => issue.Handle(new(early.Id, "1"), default));

        var mode = new SetFiscalModeCommandHandler(t.Db, t.User, t.Clock, providers);
        await Assert.ThrowsAsync<InvalidOperationException>(() => mode.Handle(new((FiscalMode)99), default));
        await mode.Handle(new(FiscalMode.Manual), default);

        var paid = Pay(30, 1);
        var insurer = Pay(20, 2, claim: 7);
        var refund = Pay(-10, 3);
        var day = await list.Handle(new GetFiscalPaymentsQuery(new DateOnly(2026, 11, 30), false), default);
        Assert.Equal([paid.Id, refund.Id], day.Payments.Select(p => p.PaymentId));   // neither the earlier payment nor the insurer's
        Assert.Equal(2, day.MissingTotal);
        await Assert.ThrowsAsync<NotFoundException>(() => issue.Handle(new(early.Id, "1"), default));
        await Assert.ThrowsAsync<NotFoundException>(() => issue.Handle(new(insurer.Id, "1"), default));

        await Assert.ThrowsAsync<InvalidOperationException>(() => issue.Handle(new(refund.Id, "F-2"), default));   // original first
        await Assert.ThrowsAsync<InvalidOperationException>(() => issue.Handle(new(paid.Id, " "), default));
        await issue.Handle(new(paid.Id, " F-1 "), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => issue.Handle(new(refund.Id, "F-1"), default));   // number taken
        await issue.Handle(new(refund.Id, "F-2"), default);
        Assert.Equal("F-1", t.Db.FiscalReceipts.Single(x => x.PaymentId == refund.Id).CorrectsNumber);
        Assert.Equal(0, (await list.Handle(new GetFiscalPaymentsQuery(null, true), default)).MissingTotal);

        await Assert.ThrowsAsync<InvalidOperationException>(() => issue.Handle(new(paid.Id, "F-9"), default));
        await issue.Handle(new(paid.Id, "F-9", "gabim gjatë shkrimit"), default);
        Assert.Equal(2, t.Db.FiscalReceipts.Count());
        Assert.Contains(t.Db.AuditLogs, a => a.Action == "FiscalNumberCorrected" && a.Description!.StartsWith("F-1 -> F-9"));
        Assert.False(new IssueFiscalReceiptCommandValidator().Validate(new IssueFiscalReceiptCommand(1, "<b>")).IsValid);
    }

    [Fact]
    public async Task Another_hospitals_payment_is_not_found()
    {
        using var t = new TestDb();
        t.Db.Hospitals.AddRange(new Hospital { Id = 1, Name = "A" }, new Hospital { Id = 2, Name = "B", FiscalMode = FiscalMode.Manual, FiscalSince = t.Clock.UtcNow.AddDays(-1) });
        var patient = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(patient.Id, 10);
        var p = new Payment { InvoiceId = invoice.Id, Amount = 10, PaymentDate = t.Clock.UtcNow };
        t.Db.Payments.Add(p);
        await t.Db.SaveChangesAsync();
        var foreign = new FakeCurrentUser { HospitalId = 2 };
        using var db = t.ContextFor(foreign);
        await Assert.ThrowsAsync<NotFoundException>(() => new IssueFiscalReceiptCommandHandler(db, foreign, t.Clock, [new ManualFiscalProvider()]).Handle(new(p.Id, "1"), default));
    }
}
