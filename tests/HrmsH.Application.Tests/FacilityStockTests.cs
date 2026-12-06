using HrmsH.Application.Pharmacy.Products.Queries;
using HrmsH.Application.Pharmacy.Stock.Commands;
using HrmsH.Application.Pharmacy.Stock.Facilities;
using HrmsH.Application.Pharmacy.Stock.StockAllocation;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Pharmacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class FacilityStockTests
{
    private static readonly DateTime Later = new(2027, 6, 30);

    private static async Task<(Facility Main, Facility Branch, Product Product, StockBatch InMain, StockBatch InBranch)> SeedAsync(TestDb t)
    {
        var main = new Facility { HospitalId = 1, Name = "Qendra" };
        var branch = new Facility { HospitalId = 1, Name = "Dega Lindje" };
        t.Db.Facilities.AddRange(main, branch);
        await t.Db.SaveChangesAsync();
        var product = await t.AddProductAsync();
        var inMain = new StockBatch { FacilityId = main.Id, ProductId = product.Id, BatchNumber = "L1", ExpiryDate = Later, UnitCost = 1m, QuantityOnHand = 5 };
        var inBranch = new StockBatch { FacilityId = branch.Id, ProductId = product.Id, BatchNumber = "L2", ExpiryDate = Later.AddMonths(1), UnitCost = 1.2m, QuantityOnHand = 7 };
        t.Db.StockBatches.AddRange(inMain, inBranch);
        await t.Db.SaveChangesAsync();
        return (main, branch, product, inMain, inBranch);
    }

    [Fact]
    public async Task A_facility_sells_and_counts_only_its_own_stock()
    {
        using var t = new TestDb();
        var (main, _, product, inMain, _) = await SeedAsync(t);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new FefoStockAllocator(t.Db, main.Id).AllocateForSale(product.Id, 6, default));
        var ok = await new FefoStockAllocator(t.Db, main.Id).AllocateForSale(product.Id, 5, default);
        Assert.Equal(inMain.Id, Assert.Single(ok.Chunks).StockBatchId);
        Assert.Equal(2, (await new FefoStockAllocator(t.Db).AllocateForSale(product.Id, 12, default)).Chunks.Count);   // all facilities

        t.Facility.ActiveFacilityId = main.Id;
        Assert.Equal(5, (await new GetProductsQueryHandler(t.Db, t.Facility).Handle(new GetProductsQuery(null, null), default)).Items.Single().OnHand);
        t.Facility.ActiveFacilityId = null;
        Assert.Equal(12, (await new GetProductsQueryHandler(t.Db, t.Facility).Handle(new GetProductsQuery(null, null), default)).Items.Single().OnHand);
    }

    [Fact]
    public async Task New_stock_goes_to_the_active_or_chosen_facility_and_must_be_placed_when_there_are_several()
    {
        using var t = new TestDb();
        var (main, branch, product, _, _) = await SeedAsync(t);
        var create = new CreateStockBatchCommandHandler(t.Db, t.Facility, t.User);

        await Assert.ThrowsAsync<InvalidOperationException>(() => create.Handle(new CreateStockBatchCommand(product.Id, "N1", Later, 10, 1m), default));
        Assert.Equal(branch.Id, (await create.Handle(new CreateStockBatchCommand(product.Id, "N1", Later, 10, 1m, branch.Id), default)).FacilityId);
        t.Facility.ActiveFacilityId = main.Id;
        Assert.Equal(main.Id, (await create.Handle(new CreateStockBatchCommand(product.Id, "N2", Later, 10, 1m), default)).FacilityId);

        var foreign = new Facility { HospitalId = 2, Name = "Spitali tjetër" };
        t.Db.Facilities.Add(foreign);
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => create.Handle(new CreateStockBatchCommand(product.Id, "N3", Later, 1, 1m, foreign.Id), default));
    }

    [Fact]
    public async Task A_hospital_with_one_facility_places_new_stock_there_automatically()
    {
        using var t = new TestDb();
        var only = new Facility { HospitalId = 1, Name = "Vetëm" };
        t.Db.Facilities.Add(only);
        await t.Db.SaveChangesAsync();
        var product = await t.AddProductAsync();
        var dto = await new CreateStockBatchCommandHandler(t.Db, t.Facility, t.User).Handle(new CreateStockBatchCommand(product.Id, "A", Later, 3, 1m), default);
        Assert.Equal(only.Id, dto.FacilityId);
    }

    [Fact]
    public async Task Transfer_splits_the_batch_keeps_its_details_and_records_both_movements()
    {
        using var t = new TestDb();
        var (main, branch, product, inMain, _) = await SeedAsync(t);
        var transfer = new TransferStockCommandHandler(t.Db, t.User, t.Clock);

        var r = await transfer.Handle(new TransferStockCommand(inMain.Id, branch.Id, 3, "urgjencë"), default);

        Assert.Equal(2, r.RemainingInSource);
        var moved = await t.Db.StockBatches.SingleAsync(b => b.Id == r.ToBatchId);
        Assert.Equal((branch.Id, "L1", Later, 1m, 3), (moved.FacilityId!.Value, moved.BatchNumber!, moved.ExpiryDate!.Value, moved.UnitCost!.Value, moved.QuantityOnHand));
        var movements = await t.Db.StockMovements.OrderBy(m => m.Id).ToListAsync();
        Assert.Equal(new[] { StockMovementType.TransferOut, StockMovementType.TransferIn }, movements.Select(m => m.Type));
        Assert.Equal(new int?[] { main.Id, branch.Id }, movements.Select(m => m.FacilityId));

        // a second transfer of the same lot lands in the same batch
        var again = await transfer.Handle(new TransferStockCommand(inMain.Id, branch.Id, 2, null), default);
        Assert.Equal(r.ToBatchId, again.ToBatchId);
        Assert.Equal(5, (await t.Db.StockBatches.SingleAsync(b => b.Id == r.ToBatchId)).QuantityOnHand);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transfer.Handle(new TransferStockCommand(inMain.Id, branch.Id, 1, null), default));   // nothing left
        await Assert.ThrowsAsync<InvalidOperationException>(() => transfer.Handle(new TransferStockCommand(r.ToBatchId, branch.Id, 1, null), default));  // same facility
        Assert.False(new TransferStockCommandValidator().Validate(new TransferStockCommand(inMain.Id, branch.Id, 0, null)).IsValid);

        var overview = await new GetFacilityStockQueryHandler(t.Db, t.User, t.Clock).Handle(new GetFacilityStockQuery(null), default);
        var row = Assert.Single(overview.Rows);
        Assert.Equal(12, row.Total);
        Assert.Equal(12, row.ByFacility[branch.Id]);
        Assert.False(row.ByFacility.ContainsKey(main.Id) && row.ByFacility[main.Id] > 0);
    }

    [Fact]
    public async Task Legacy_batches_are_assigned_whole_and_other_hospitals_stock_is_hidden()
    {
        using var t = new TestDb();
        var (main, _, product, _, _) = await SeedAsync(t);
        var legacy = await t.AddBatchAsync(product.Id, 4, Later);

        var before = await new GetFacilityStockQueryHandler(t.Db, t.User, t.Clock).Handle(new GetFacilityStockQuery(null), default);
        Assert.True(before.HasUnassigned);

        var r = await new TransferStockCommandHandler(t.Db, t.User, t.Clock).Handle(new TransferStockCommand(legacy.Id, main.Id, 4, null), default);
        Assert.Equal(legacy.Id, r.ToBatchId);
        Assert.Equal(main.Id, (await t.Db.StockBatches.SingleAsync(b => b.Id == legacy.Id)).FacilityId);

        var foreign = new Facility { HospitalId = 2, Name = "Spitali tjetër" };
        t.Db.Facilities.Add(foreign);
        await t.Db.SaveChangesAsync();
        t.Db.StockBatches.Add(new StockBatch { FacilityId = foreign.Id, ProductId = product.Id, QuantityOnHand = 50, UnitCost = 1m });
        await t.Db.SaveChangesAsync();

        using var hospital1 = t.ContextFor(new FakeCurrentUser { HospitalId = 1 });
        Assert.Equal(16, await hospital1.StockBatches.SumAsync(b => b.QuantityOnHand));
    }
}
