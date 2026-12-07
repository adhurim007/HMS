using HrmsH.Application.Pharmacy.Sales.Commands;
using HrmsH.Application.Pharmacy.Sales.Queries;
using HrmsH.Domain.Billing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PharmacySalesTests
{
    private static GetPharmacySalesQueryHandler List(TestDb t) => new(t.Db, t.Facility, t.Clock);
    private static CreatePharmacySaleCommandHandler Sell(TestDb t) => new(t.Db, t.Facility, t.User, t.Clock);

    private static async Task<Invoice> SaleAsync(TestDb t, int patientId, int productId, decimal total, DateTime date, int? facilityId = null)
    {
        var i = await t.AddInvoiceAsync(patientId, total);
        i.InvoiceDate = date;
        i.Status = InvoiceStatus.Unpaid;
        i.FacilityId = facilityId;
        t.Db.InvoiceItems.Add(new InvoiceItem { InvoiceId = i.Id, ProductId = productId, Description = "Paracetamol", Quantity = 2, UnitPrice = total / 2, LineTotal = total });
        await t.Db.SaveChangesAsync();
        return i;
    }

    [Fact]
    public async Task Lists_only_pharmacy_invoices_with_what_is_owed()
    {
        using var t = new TestDb();
        var p = await t.AddPatientAsync("Arta Krasniqi");
        var product = await t.AddProductAsync();
        var today = t.Clock.UtcNow;

        var paid = await SaleAsync(t, p.Id, product.Id, 10m, today);
        paid.PaidAmount = 10m;
        paid.Status = InvoiceStatus.Paid;
        t.Db.Payments.Add(new Payment { InvoiceId = paid.Id, Amount = 10m, Method = "Cash", PaymentDate = today });
        var insured = await SaleAsync(t, p.Id, product.Id, 20m, today.AddHours(-1));
        insured.InsurerAmount = 15m;
        var old = await SaleAsync(t, p.Id, product.Id, 8m, today.AddDays(-5));
        var cancelled = await SaleAsync(t, p.Id, product.Id, 99m, today);
        cancelled.Status = InvoiceStatus.Cancelled;

        // A consultation, and one that mixes a medicine with a service: the desk's, not the pharmacy's.
        var mixed = await SaleAsync(t, p.Id, product.Id, 30m, today);
        t.Db.InvoiceItems.Add(new InvoiceItem { InvoiceId = mixed.Id, Description = "Konsultë", Quantity = 1, UnitPrice = 5m, LineTotal = 5m });
        await t.AddInvoiceAsync(p.Id, 40m);
        await t.Db.SaveChangesAsync();

        var day = DateOnly.FromDateTime(today);
        var res = await List(t).Handle(new GetPharmacySalesQuery(day, day), default);
        Assert.Equal(new[] { paid.Id, insured.Id }, res.Items.Select(x => x.Id));
        Assert.Equal(30m, res.SoldTotal);
        Assert.Equal(5m, res.OutstandingTotal);
        Assert.Equal("Arta Krasniqi", res.Items[0].PatientName);
        Assert.Equal(new PharmacySaleLineDto("Paracetamol", 2), Assert.Single(res.Items[0].Lines));

        var unpaid = await List(t).Handle(new GetPharmacySalesQuery(Unpaid: true), default);
        Assert.Equal(new[] { insured.Id, old.Id }, unpaid.Items.Select(x => x.Id));
        Assert.Equal(13m, unpaid.OutstandingTotal);
    }

    [Fact]
    public async Task Filters_by_facility_and_text_and_pages()
    {
        using var t = new TestDb();
        var a = await t.AddPatientAsync("Arta Krasniqi");
        var b = await t.AddPatientAsync("Blerim Hoxha");
        var product = await t.AddProductAsync();
        var here = await SaleAsync(t, a.Id, product.Id, 10m, t.Clock.UtcNow, 1);
        var here2 = await SaleAsync(t, b.Id, product.Id, 10m, t.Clock.UtcNow.AddMinutes(-1), 1);
        await SaleAsync(t, a.Id, product.Id, 10m, t.Clock.UtcNow, 2);
        t.Facility.ActiveFacilityId = 1;

        Assert.Equal(here2.Id, Assert.Single((await List(t).Handle(new GetPharmacySalesQuery(Search: "Hoxha"), default)).Items).Id);
        Assert.Equal(here.Id, Assert.Single((await List(t).Handle(new GetPharmacySalesQuery(Search: here.InvoiceNumber), default)).Items).Id);

        var second = await List(t).Handle(new GetPharmacySalesQuery(Page: 2, PageSize: 1), default);
        Assert.Equal(2, second.TotalCount);
        Assert.Equal(20m, second.SoldTotal);
        Assert.Equal(here2.Id, Assert.Single(second.Items).Id);
    }

    [Fact]
    public async Task A_medicine_without_a_price_or_taken_off_sale_is_not_sold()
    {
        using var t = new TestDb();
        var p = await t.AddPatientAsync();
        var product = await t.AddProductAsync();
        await t.AddBatchAsync(product.Id, 10, null);

        product.DefaultSalePrice = null;
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Sell(t).Handle(new CreatePharmacySaleCommand(p.Id, [new(product.Id, 1)]), default));

        product.DefaultSalePrice = 3m;
        product.IsActive = false;
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Sell(t).Handle(new CreatePharmacySaleCommand(p.Id, [new(product.Id, 1)]), default));
        Assert.Empty(await t.Db.Invoices.ToListAsync());

        product.IsActive = true;
        await t.Db.SaveChangesAsync();
        Assert.Equal(6m, (await Sell(t).Handle(new CreatePharmacySaleCommand(p.Id, [new(product.Id, 2)]), default)).TotalAmount);
    }
}
