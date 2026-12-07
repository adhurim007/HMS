using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Invoices.Commands;
using HrmsH.Application.Billing.Payments.Commands;
using HrmsH.Application.Common.Behaviors;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Pharmacy.Stock.StockAllocation;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class FefoStockAllocatorTests
{
    [Fact]
    public async Task Skips_expired_batches_and_takes_earliest_valid_expiry_first()
    {
        using var t = new TestDb();
        var product = await t.AddProductAsync();
        var today = DateTime.UtcNow.Date;
        await t.AddBatchAsync(product.Id, 100, today.AddDays(-1));              // expired: must never be used
        var soon = await t.AddBatchAsync(product.Id, 3, today.AddDays(10), 2m);
        var later = await t.AddBatchAsync(product.Id, 10, today.AddDays(200), 3m);

        var result = await new FefoStockAllocator(t.Db).AllocateForSale(product.Id, 5, default);

        Assert.Equal(2, result.Chunks.Count);
        Assert.Equal(soon.Id, result.Chunks[0].StockBatchId);
        Assert.Equal(3, result.Chunks[0].Quantity);
        Assert.Equal(later.Id, result.Chunks[1].StockBatchId);
        Assert.Equal(2, result.Chunks[1].Quantity);
        Assert.Equal(3 * 2m + 2 * 3m, result.TotalCost);
    }

    [Fact]
    public async Task Throws_when_only_expired_stock_is_available()
    {
        using var t = new TestDb();
        var product = await t.AddProductAsync();
        await t.AddBatchAsync(product.Id, 50, DateTime.UtcNow.Date.AddDays(-30));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FefoStockAllocator(t.Db).AllocateForSale(product.Id, 1, default));
        Assert.Contains("non-expired", ex.Message);
    }
}

public sealed class AddPaymentTests
{
    [Fact]
    public async Task Rejects_payment_larger_than_outstanding_balance()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(patient.Id, 100m);
        await t.OpenShiftAsync();
        var handler = new AddPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock);

        await handler.Handle(new AddPaymentCommand(null, invoice.Id, 60m, "Cash", null, null), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(new AddPaymentCommand(null, invoice.Id, 50m, "Cash", null, null), default));
        Assert.Contains("exceeds the outstanding balance", ex.Message);

        var saved = await t.Db.Invoices.SingleAsync(x => x.Id == invoice.Id);
        Assert.Equal(60m, saved.PaidAmount);
        Assert.Equal(InvoiceStatus.PartiallyPaid, saved.Status);
    }

    [Fact]
    public async Task Exact_remaining_amount_marks_invoice_paid()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(patient.Id, 80m);
        var handler = new AddPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock);

        await handler.Handle(new AddPaymentCommand(null, invoice.Id, 80m, "Card", null, null), default);

        Assert.Equal(InvoiceStatus.Paid, (await t.Db.Invoices.SingleAsync()).Status);
    }
}

public sealed class CreateInvoiceTests
{
    [Fact]
    public async Task Catalogue_service_uses_server_price_not_client_price()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var service = new ServiceItem { Code = "CONS", Name = "Consultation", Price = 25m };
        t.Db.ServiceItems.Add(service);
        await t.Db.SaveChangesAsync();

        var handler = new CreateInvoiceCommandHandler(t.Db, t.Facility, t.Clock);
        var dto = await handler.Handle(new CreateInvoiceCommand(null, patient.Id, null,
        [
            new InvoiceLineInput(null, null, service.Id, null, "Consultation", UnitPrice: 0.01m, Quantity: 2)
        ]), default);

        Assert.Equal(50m, dto.TotalAmount);
        Assert.Equal(25m, dto.Items.Single().UnitPrice);
        Assert.StartsWith("INV-", dto.InvoiceNumber);
    }

    [Fact]
    public async Task Product_lines_are_rejected_so_stock_is_not_bypassed()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var product = await t.AddProductAsync();
        var handler = new CreateInvoiceCommandHandler(t.Db, t.Facility, t.Clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new CreateInvoiceCommand(null, patient.Id, null,
        [
            new InvoiceLineInput(null, null, null, product.Id, "Paracetamol", 5m, 1)
        ]), default));
    }

    [Fact]
    public async Task Visit_services_are_billed_once_and_doctor_share_applies_to_visit_revenue()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var doctor = new StaffMember { FullName = "Dr. Test", StaffType = StaffType.Doctor };
        var service = new ServiceItem { Code = "CONS", Name = "Consultation", Price = 30m };
        t.Db.AddRange(doctor, service);
        await t.Db.SaveChangesAsync();

        var visit = new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = t.Clock.UtcNow };
        t.Db.Visits.Add(visit);
        await t.Db.SaveChangesAsync();
        var vs = new VisitService { VisitId = visit.Id, ServiceItemId = service.Id, UnitPrice = 30m, Quantity = 1 };
        t.Db.VisitServices.Add(vs);
        t.Db.DoctorRevenueRules.Add(new DoctorRevenueRule
        {
            DoctorId = doctor.Id, MinVisitsPerDay = 1, DoctorSharePercent = 40m, HospitalSharePercent = 60m, IsActive = true
        });
        await t.Db.SaveChangesAsync();

        var handler = new CreateInvoiceCommandHandler(t.Db, t.Facility, t.Clock);
        var line = new InvoiceLineInput(vs.Id, null, null, null, "", 0m, 1);
        await handler.Handle(new CreateInvoiceCommand(null, patient.Id, null, [line]), default);

        var share = await t.Db.DoctorRevenueShares.SingleAsync();
        Assert.Equal(12m, share.DoctorAmount);
        Assert.Equal(18m, share.HospitalAmount);
        Assert.True((await t.Db.VisitServices.SingleAsync()).IsBilled);

        await Assert.ThrowsAsync<NotFoundException>(
            () => handler.Handle(new CreateInvoiceCommand(null, patient.Id, null, [line]), default));
    }
}

public sealed class CashRegisterTests
{
    [Fact]
    public async Task Payments_link_to_open_shift_and_close_records_difference()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(patient.Id, 200m);

        var open = new OpenCashRegisterSessionCommandHandler(t.Db, t.User, t.Facility, t.Clock);
        var session = await open.Handle(new OpenCashRegisterSessionCommand(50m, null), default);

        var pay = new AddPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock);
        await pay.Handle(new AddPaymentCommand(null, invoice.Id, 70m, "Cash", null, null), default);
        await pay.Handle(new AddPaymentCommand(null, invoice.Id, 30m, "Card", null, null), default);

        Assert.All(await t.Db.Payments.ToListAsync(), p => Assert.Equal(session.Id, p.CashRegisterSessionId));

        var close = new CloseCashRegisterSessionCommandHandler(t.Db, t.User, t.Clock);
        var closed = await close.Handle(new CloseCashRegisterSessionCommand(session.Id, 115m, "short 5"), default);

        Assert.Equal(CashRegisterSessionStatus.Closed, closed.Status);
        Assert.Equal(100m, closed.TotalCollected);
        Assert.Equal(70m, closed.CashCollected);
        Assert.Equal(120m, closed.ExpectedCash);     // 50 float + 70 cash
        Assert.Equal(-5m, closed.Difference);
    }

    [Fact]
    public async Task Cannot_open_two_shifts_and_others_cannot_close_yours()
    {
        using var t = new TestDb();
        var open = new OpenCashRegisterSessionCommandHandler(t.Db, t.User, t.Facility, t.Clock);
        var session = await open.Handle(new OpenCashRegisterSessionCommand(0m, null), default);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => open.Handle(new OpenCashRegisterSessionCommand(0m, null), default));

        var otherUser = new FakeCurrentUser { UserId = 99 };
        var close = new CloseCashRegisterSessionCommandHandler(t.Db, otherUser, t.Clock);
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => close.Handle(new CloseCashRegisterSessionCommand(session.Id, 0m, null), default));
    }
}

public sealed class FacilityAccessBehaviorTests
{
    [Fact]
    public async Task Blocks_requests_for_facilities_the_user_cannot_access()
    {
        var access = new FakeFacilityAccess();
        access.Allowed.Add(1);
        var behavior = new FacilityAccessBehavior<AddPaymentCommand, Application.Billing.Invoices.Dtos.PaymentDto>(access);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => behavior.Handle(
            new AddPaymentCommand(2, 1, 1m, null, null, null),
            _ => Task.FromResult<Application.Billing.Invoices.Dtos.PaymentDto>(null!),
            default));

        var called = false;
        await behavior.Handle(
            new AddPaymentCommand(1, 1, 1m, null, null, null),
            _ => { called = true; return Task.FromResult<Application.Billing.Invoices.Dtos.PaymentDto>(null!); },
            default);
        Assert.True(called);
    }
}
