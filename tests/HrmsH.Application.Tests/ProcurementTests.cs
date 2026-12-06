using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Pharmacy.Procurement;
using HrmsH.Application.Pharmacy.Purchases.Commands;
using HrmsH.Domain.Pharmacy;
using HrmsH.Infrastructure.Documents;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class ProcurementTests
{
    private sealed class PurchaseMediator : IMediator
    {
        private readonly TestDb _t;
        public PurchaseMediator(TestDb t) => _t = t;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => request switch
        {
            CreatePurchaseInvoiceCommand c => (Task<TResponse>)(object)new CreatePurchaseInvoiceCommandHandler(_t.Db, _t.Facility, _t.User).Handle(c, cancellationToken),
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private static async Task<(Supplier Supplier, Product A, Product B)> SeedAsync(TestDb t)
    {
        // The order's facility belongs to the user's hospital (purchase orders are hospital-scoped through it).
        var facility = new HrmsH.Domain.Organization.Facility { HospitalId = t.User.HospitalId!.Value, Name = "Pharmacy" };
        t.Db.Facilities.Add(facility);
        await t.Db.SaveChangesAsync();
        t.Facility.ActiveFacilityId = facility.Id;
        var supplier = new Supplier { Name = "Medifarm", LeadTimeDays = 4 };
        t.Db.Suppliers.Add(supplier);
        var a = await t.AddProductAsync(2.5m);
        var b = await t.AddProductAsync(4m);
        a.ReorderLevel = 50;
        b.ReorderLevel = 10;
        await t.Db.SaveChangesAsync();
        await t.AddBatchAsync(a.Id, 20, DateTime.UtcNow.Date.AddDays(200), 1.2m);   // below reorder level
        await t.AddBatchAsync(b.Id, 30, DateTime.UtcNow.Date.AddDays(200), 2m);     // fine
        return (supplier, a, b);
    }

    [Fact]
    public async Task Suggestions_refill_to_twice_the_reorder_level_minus_open_orders()
    {
        using var t = new TestDb();
        var (supplier, a, _) = await SeedAsync(t);

        var first = await new GetReorderSuggestionsQueryHandler(t.Db, t.Clock).Handle(new GetReorderSuggestionsQuery(), default);
        var s = Assert.Single(first);
        Assert.Equal(a.Id, s.ProductId);
        Assert.Equal(80, s.SuggestedQuantity);          // 2 × 50 − 20
        Assert.Equal(1.2m, s.LastUnitCost);

        await new CreatePurchaseOrderCommandHandler(t.Db, t.Facility, t.User, t.Clock)
            .Handle(new CreatePurchaseOrderCommand(supplier.Id, null, null, [new PurchaseOrderLineInput(a.Id, 60, 1.2m)]), default);
        var second = await new GetReorderSuggestionsQueryHandler(t.Db, t.Clock).Handle(new GetReorderSuggestionsQuery(), default);
        Assert.Equal(60, second.Single().OnOrder);
        Assert.Equal(20, second.Single().SuggestedQuantity);
    }

    [Fact]
    public async Task Order_is_sent_received_in_parts_and_goods_go_into_stock()
    {
        using var t = new TestDb();
        var (supplier, a, b) = await SeedAsync(t);
        var po = await new CreatePurchaseOrderCommandHandler(t.Db, t.Facility, t.User, t.Clock).Handle(new CreatePurchaseOrderCommand(
            supplier.Id, null, "urgent", [new PurchaseOrderLineInput(a.Id, 100, 1.2m), new PurchaseOrderLineInput(b.Id, 10, 2m)]), default);
        Assert.Equal(140m, po.TotalAmount);
        Assert.StartsWith("PO-", po.OrderNumber);

        var receive = new ReceivePurchaseOrderCommandHandler(t.Db, new PurchaseMediator(t), t.Clock);
        var lineA = po.Lines.Single(l => l.ProductId == a.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // draft: not sent yet
            receive.Handle(new ReceivePurchaseOrderCommand(po.Id, null, 0, [new ReceiveLineInput(lineA.Id, 10, "L1", DateTime.UtcNow.AddYears(1), null)]), default));

        var sent = await new ChangePurchaseOrderCommandHandler(t.Db, t.Clock).Handle(new ChangePurchaseOrderCommand(po.Id, PurchaseOrderAction.Send), default);
        Assert.Equal(PurchaseOrderStatus.Ordered, sent.Status);
        Assert.Equal(t.Clock.UtcNow.Date.AddDays(4), sent.ExpectedAt);  // supplier lead time

        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // more than ordered
            receive.Handle(new ReceivePurchaseOrderCommand(po.Id, null, 0, [new ReceiveLineInput(lineA.Id, 101, "L1", DateTime.UtcNow.AddYears(1), null)]), default));

        var partial = await receive.Handle(new ReceivePurchaseOrderCommand(po.Id, "DN-55", 0,
            [new ReceiveLineInput(lineA.Id, 60, "LOT-A1", DateTime.UtcNow.AddYears(2), 1.1m)]), default);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, partial.Status);
        Assert.Equal(40, partial.Lines.Single(l => l.ProductId == a.Id).QuantityOutstanding);

        var batch = await t.Db.StockBatches.SingleAsync(x => x.BatchNumber == "LOT-A1");
        Assert.Equal(60, batch.QuantityOnHand);
        Assert.Equal(1.1m, batch.UnitCost);
        var invoice = await t.Db.PharmacyPurchaseInvoices.SingleAsync();
        Assert.Equal(po.Id, invoice.PurchaseOrderId);
        Assert.Equal(supplier.Id, invoice.SupplierId);
        Assert.Equal("DN-55", invoice.SupplierReference);

        // Supplier cannot deliver the rest: close the order.
        var closed = await new ChangePurchaseOrderCommandHandler(t.Db, t.Clock).Handle(new ChangePurchaseOrderCommand(po.Id, PurchaseOrderAction.Close), default);
        Assert.Equal(PurchaseOrderStatus.Received, closed.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ChangePurchaseOrderCommandHandler(t.Db, t.Clock).Handle(new ChangePurchaseOrderCommand(po.Id, PurchaseOrderAction.Cancel), default));
    }

    [Fact]
    public void Validation_blocks_duplicate_lines_expired_goods_and_overpayment()
    {
        var order = new CreatePurchaseOrderCommandValidator().Validate(new CreatePurchaseOrderCommand(1, null, null,
            [new PurchaseOrderLineInput(5, 1, 1), new PurchaseOrderLineInput(5, 2, 1)]));
        Assert.False(order.IsValid);

        var purchase = new CreatePurchaseInvoiceCommandValidator();
        Assert.False(purchase.Validate(new CreatePurchaseInvoiceCommand(null, "S", null, 0,
            [new PharmacyPurchaseInvoiceItemInput(1, "B", DateTime.UtcNow.AddDays(-1), 5, 1)])).IsValid);
        Assert.False(purchase.Validate(new CreatePurchaseInvoiceCommand(null, "S", null, 100,
            [new PharmacyPurchaseInvoiceItemInput(1, "B", DateTime.UtcNow.AddYears(1), 5, 1)])).IsValid);
    }

    [Fact]
    public void Purchase_order_pdf_renders()
    {
        var order = new PurchaseOrderDto
        {
            Id = 1, OrderNumber = "PO-2026-00001", SupplierId = 1, SupplierName = "Medifarm", Status = PurchaseOrderStatus.Ordered,
            CreatedAt = DateTime.UtcNow, OrderedAt = DateTime.UtcNow, ExpectedAt = DateTime.UtcNow.AddDays(3), TotalAmount = 120,
            Lines = [new PurchaseOrderLineDto(1, 1, "Paracetamol 500mg", 100, 0, 100, 1.2m, 120)]
        };
        var pdf = new QuestPdfPurchaseOrderRenderer().RenderPurchaseOrder(new PurchaseOrderPrintModel(
            new DocumentHeader("Spitali", "Prishtinë", "Farmacia"), order,
            new SupplierDto(1, "Medifarm", "MF", "Agron", "+383 44 000 000", "orders@medifarm.example", "Rr. B, Prishtinë", 3, true),
            DateTime.Now, "pharmacist"));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
