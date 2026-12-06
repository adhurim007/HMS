using System.Text;
using HrmsH.Application.Billing.Expenses;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Pharmacy.Products;
using HrmsH.Application.Pharmacy.Products.Commands;
using HrmsH.Application.Pharmacy.Stock.Transfers;
using HrmsH.Application.Pharmacy.Stock.WriteOffs;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Pharmacy;
using Xunit;

namespace HrmsH.Application.Tests;

public class PharmacyStockFlowTests
{
    // Clock: 2026-11-30 10:00 UTC.
    private static async Task<(Facility Main, Facility Branch)> FacilitiesAsync(TestDb t)
    {
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Spitali" });
        var main = new Facility { HospitalId = 1, Name = "Qendra" };
        var branch = new Facility { HospitalId = 1, Name = "Dega Veri" };
        t.Db.Facilities.AddRange(main, branch);
        await t.Db.SaveChangesAsync();
        return (main, branch);
    }

    private static async Task<StockBatch> BatchAsync(TestDb t, int productId, int facilityId, int qty, DateTime? expiry, decimal cost, string number)
    {
        var b = new StockBatch { ProductId = productId, FacilityId = facilityId, QuantityOnHand = qty, ExpiryDate = expiry, UnitCost = cost, BatchNumber = number };
        t.Db.StockBatches.Add(b);
        await t.Db.SaveChangesAsync();
        return b;
    }

    [Fact]
    public async Task A_transfer_is_requested_shipped_earliest_expiry_first_and_received_with_the_same_batches()
    {
        using var t = new TestDb();
        var (main, branch) = await FacilitiesAsync(t);
        var product = await t.AddProductAsync();
        var expired = await BatchAsync(t, product.Id, main.Id, 50, new DateTime(2026, 11, 1), 1m, "OLD");
        var soon = await BatchAsync(t, product.Id, main.Id, 6, new DateTime(2027, 1, 31), 1.2m, "A1");
        var later = await BatchAsync(t, product.Id, main.Id, 30, new DateTime(2027, 6, 30), 1.1m, "B2");

        // The branch asks the main facility for 10.
        t.Facility.ActiveFacilityId = branch.Id;
        var req = await new RequestStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock)
            .Handle(new RequestStockTransferCommand(main.Id, null, "Mungon në degë", [new TransferLineInput(product.Id, 10)]), default);
        Assert.Equal(StockTransferStatus.Requested, req.Status);
        Assert.Equal("in", req.Direction);
        Assert.StartsWith("TR-2026-", req.Number);

        // Only the sender ships.
        var ship = new ShipStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ship.Handle(new ShipStockTransferCommand(req.Id, null), default));
        t.Facility.ActiveFacilityId = main.Id;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ship.Handle(new ShipStockTransferCommand(req.Id, [new ShipLineInput(req.Lines[0].Id, 11)]), default));   // more than asked

        var shipped = await ship.Handle(new ShipStockTransferCommand(req.Id, null), default);
        Assert.Equal(StockTransferStatus.Shipped, shipped.Status);
        Assert.Equal(["A1", "B2"], shipped.Lines[0].Picks.Select(p => p.BatchNumber));   // never the expired batch
        Assert.Equal([6, 4], shipped.Lines[0].Picks.Select(p => p.Quantity));
        Assert.Equal(0, soon.QuantityOnHand);
        Assert.Equal(26, later.QuantityOnHand);
        Assert.Equal(50, expired.QuantityOnHand);

        // In transit: the branch has nothing yet; then it confirms.
        Assert.DoesNotContain(t.Db.StockBatches, b => b.FacilityId == branch.Id);
        t.Facility.ActiveFacilityId = branch.Id;
        var received = await new ReceiveStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock)
            .Handle(new ReceiveStockTransferCommand(req.Id, "Në rregull"), default);
        Assert.Equal(StockTransferStatus.Received, received.Status);

        var atBranch = t.Db.StockBatches.Where(b => b.FacilityId == branch.Id).OrderBy(b => b.ExpiryDate).ToList();
        Assert.Equal(["A1", "B2"], atBranch.Select(b => b.BatchNumber));
        Assert.Equal([6, 4], atBranch.Select(b => b.QuantityOnHand));
        Assert.Equal([1.2m, 1.1m], atBranch.Select(b => b.UnitCost!.Value));
        Assert.Equal(2, t.Db.StockMovements.Count(m => m.Type == StockMovementType.TransferIn && m.FacilityId == branch.Id));

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock)
            .Handle(new CancelStockTransferCommand(req.Id, "Gabim"), default));
    }

    [Fact]
    public async Task Cancelling_a_shipped_transfer_puts_the_stock_back_and_shortages_are_refused()
    {
        using var t = new TestDb();
        var (main, branch) = await FacilitiesAsync(t);
        var product = await t.AddProductAsync();
        var batch = await BatchAsync(t, product.Id, main.Id, 5, new DateTime(2027, 3, 1), 2m, "C3");

        var req = await new RequestStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock)
            .Handle(new RequestStockTransferCommand(main.Id, branch.Id, null, [new TransferLineInput(product.Id, 8)]), default);
        var ship = new ShipStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ship.Handle(new ShipStockTransferCommand(req.Id, null), default));   // only 5
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ship.Handle(new ShipStockTransferCommand(req.Id, [new ShipLineInput(req.Lines[0].Id, 0)]), default));   // nothing at all

        await ship.Handle(new ShipStockTransferCommand(req.Id, [new ShipLineInput(req.Lines[0].Id, 5)]), default);
        Assert.Equal(0, batch.QuantityOnHand);

        Assert.False(new CancelStockTransferCommandValidator().Validate(new CancelStockTransferCommand(req.Id, " ")).IsValid);
        var cancelled = await new CancelStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock)
            .Handle(new CancelStockTransferCommand(req.Id, "Dega e mori nga furnitori"), default);
        Assert.Equal(StockTransferStatus.Cancelled, cancelled.Status);
        Assert.Equal(5, batch.QuantityOnHand);

        var v = new RequestStockTransferCommandValidator();
        Assert.False(v.Validate(new RequestStockTransferCommand(main.Id, branch.Id, null, [])).IsValid);
        Assert.False(v.Validate(new RequestStockTransferCommand(main.Id, branch.Id, null,
            [new TransferLineInput(product.Id, 1), new TransferLineInput(product.Id, 2)])).IsValid);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new RequestStockTransferCommandHandler(t.Db, t.User, t.Facility, t.Clock)
            .Handle(new RequestStockTransferCommand(main.Id, main.Id, null, [new TransferLineInput(product.Id, 1)]), default));
    }

    [Fact]
    public async Task Write_offs_and_supplier_returns_take_stock_off_at_cost_and_reach_the_accounting_export()
    {
        using var t = new TestDb();
        var (main, _) = await FacilitiesAsync(t);
        t.Facility.ActiveFacilityId = main.Id;
        var product = await t.AddProductAsync();
        var expired = await BatchAsync(t, product.Id, main.Id, 12, new DateTime(2026, 11, 29), 0.5m, "EXP");
        var good = await BatchAsync(t, product.Id, main.Id, 40, new DateTime(2027, 1, 15), 2m, "OK1");
        var supplier = new Supplier { HospitalId = 1, Name = "Pharma Sh.p.k." };
        t.Db.Suppliers.Add(supplier);
        await t.Db.SaveChangesAsync();

        var expiring = await new GetExpiringStockQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetExpiringStockQuery(90), default);
        Assert.Equal(2, expiring.Batches.Count);
        Assert.True(expiring.Batches[0].Expired);
        Assert.Equal(6m, expiring.ExpiredValue);
        Assert.Equal(80m, expiring.ExpiringValue);

        var create = new CreateStockWriteOffCommandHandler(t.Db, t.User, t.Facility, t.Clock);
        // "Expired" only for batches that are.
        await Assert.ThrowsAsync<InvalidOperationException>(() => create.Handle(
            new CreateStockWriteOffCommand(StockWriteOffKind.Expired, "Skaduar", [new WriteOffLineInput(good.Id, 1)]), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => create.Handle(
            new CreateStockWriteOffCommand(StockWriteOffKind.Damaged, "Thyer", [new WriteOffLineInput(good.Id, 41)]), default));

        var w = await create.Handle(new CreateStockWriteOffCommand(StockWriteOffKind.Expired, "Skaduar më 29.11", [new WriteOffLineInput(expired.Id, 12)]), default);
        Assert.StartsWith("SH-2026-", w.Number);
        Assert.Equal(6m, w.TotalValue);
        Assert.Equal(0, expired.QuantityOnHand);

        Assert.False(new CreateStockWriteOffCommandValidator().Validate(
            new CreateStockWriteOffCommand(StockWriteOffKind.SupplierReturn, "Kthim", [new WriteOffLineInput(good.Id, 1)])).IsValid);   // no supplier
        var ret = await create.Handle(new CreateStockWriteOffCommand(StockWriteOffKind.SupplierReturn, "Paketim i dëmtuar",
            [new WriteOffLineInput(good.Id, 10)], supplier.Id, "RMA-77"), default);
        Assert.StartsWith("KF-2026-", ret.Number);
        Assert.Equal("Pharma Sh.p.k.", ret.SupplierName);
        Assert.Equal(20m, ret.TotalValue);
        Assert.Equal(30, good.QuantityOnHand);
        Assert.Equal(StockMovementType.SupplierReturn, t.Db.StockMovements.Single(m => m.StockBatchId == good.Id).Type);

        var list = await new GetStockWriteOffsQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetStockWriteOffsQuery(), default);
        Assert.Equal(26m, list.TotalValue);
        Assert.Equal(2, list.Totals.Count);

        var day = DateOnly.FromDateTime(t.Clock.UtcNow);
        var file = await new GetAccountingExportQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetAccountingExportQuery(day, day), default);
        var csv = Encoding.UTF8.GetString(file.Content);
        Assert.Contains(";STOCK_WRITE_OFF;" + w.Number + ";", csv);
        Assert.Contains(";-6.00;", csv);
        Assert.Contains(";SUPPLIER_RETURN;" + ret.Number + ";Pharma Sh.p.k.;SUPPLIER_CREDIT;", csv);
        Assert.Contains(";20.00;;RMA-77", csv);
    }

    [Fact]
    public async Task A_scanned_barcode_finds_one_product_with_its_stock()
    {
        using var t = new TestDb();
        var (main, branch) = await FacilitiesAsync(t);
        var created = await new CreateProductCommandHandler(t.Db).Handle(
            new CreateProductCommand("AMOX500", "Amoksicilinë", null, "500 mg", "kapsula", 3m, null, " 3838989123456 "), default);
        Assert.Equal("3838989123456", created.Barcode);
        await BatchAsync(t, created.Id, main.Id, 7, new DateTime(2027, 5, 1), 1m, "X");
        await BatchAsync(t, created.Id, branch.Id, 3, new DateTime(2027, 5, 1), 1m, "Y");

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateProductCommandHandler(t.Db).Handle(
            new CreateProductCommand("OTHER", "Tjetër", null, null, null, 1m, null, "3838989123456"), default));

        t.Facility.ActiveFacilityId = main.Id;
        var find = new FindProductByCodeQueryHandler(t.Db, t.Facility, t.Clock);
        var byBarcode = await find.Handle(new FindProductByCodeQuery("3838989123456"), default);
        Assert.Equal(created.Id, byBarcode.Id);
        Assert.Equal(7, byBarcode.InFacility);
        Assert.Equal(created.Id, (await find.Handle(new FindProductByCodeQuery("AMOX500"), default)).Id);
        await Assert.ThrowsAsync<NotFoundException>(() => find.Handle(new FindProductByCodeQuery("000"), default));

        Assert.False(new CreateProductCommandValidator().Validate(new CreateProductCommand("C", "N", null, null, null, 1m, null, "38<script>")).IsValid);
    }
}
