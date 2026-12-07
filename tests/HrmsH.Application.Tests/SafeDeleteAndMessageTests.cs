using System.Globalization;
using FluentValidation;
using HrmsH.Application.Billing.Installments.Commands;
using HrmsH.Application.Billing.Payments.Commands;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Organization.Departments.Commands;
using HrmsH.Application.Patients.Commands;
using HrmsH.Application.Patients.Visits.Commands;
using HrmsH.Application.Pharmacy.Products.Commands;
using HrmsH.Application.Pharmacy.Stock.Commands;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class SafeDeleteAndMessageTests
{
    private static string In(string culture, Func<string> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try { return action(); }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public async Task Patient_with_open_business_cannot_be_deleted()
    {
        using var t = new TestDb();
        Task Delete(int id) => new DeletePatientCommandHandler(t.Db, t.Clock).Handle(new DeletePatientCommand(id), default);

        var owes = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(owes.Id, 30);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(owes.Id));
        invoice.PaidAmount = 30;
        var appointment = new Appointment { PatientId = owes.Id, ScheduledStart = t.Clock.UtcNow.AddDays(1), Status = AppointmentStatus.Pending };
        t.Db.Appointments.Add(appointment);
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(owes.Id));
        appointment.Status = AppointmentStatus.Cancelled;
        var stay = new Admission { PatientId = owes.Id, AdmittedAt = t.Clock.UtcNow };
        t.Db.Admissions.Add(stay);
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Delete(owes.Id));
        stay.Status = AdmissionStatus.Discharged;
        await t.Db.SaveChangesAsync();
        await Delete(owes.Id);
        Assert.True(owes.IsDeleted);
    }

    [Fact]
    public async Task Number_of_a_deleted_patient_is_refused_with_a_message()
    {
        using var t = new TestDb();
        var old = await t.AddPatientAsync();
        old.IsDeleted = true;
        await t.Db.SaveChangesAsync();
        var create = new CreatePatientCommandHandler(t.Db, t.User, t.Facility);
        CreatePatientCommand Cmd(string mrn) => new(mrn, " Arta Gashi ", null, Gender.Female, null, null, null, null, null, null, null, null, null, null, null, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => create.Handle(Cmd(old.MedicalRecordNumber + " "), default));
        Assert.Equal("Arta Gashi", (await create.Handle(Cmd("NEW-1"), default)).FullName);
    }

    [Fact]
    public async Task Department_with_staff_and_product_with_stock_cannot_be_deleted()
    {
        using var t = new TestDb();
        var department = new Domain.Organization.Department { Name = "Kardiologji", FacilityId = 1 };
        t.Db.Departments.Add(department);
        await t.Db.SaveChangesAsync();
        t.Db.StaffMembers.Add(new StaffMember { FullName = "Dr. A", DepartmentId = department.Id });
        await t.Db.SaveChangesAsync();
        if (await t.Db.Departments.AnyAsync(d => d.Id == department.Id))
            await Assert.ThrowsAsync<InvalidOperationException>(() => new DeleteDepartmentCommandHandler(t.Db).Handle(new DeleteDepartmentCommand(department.Id), default));

        var product = await t.AddProductAsync();
        var batch = await t.AddBatchAsync(product.Id, 4, null);
        var delete = new DeleteProductCommandHandler(t.Db);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => delete.Handle(new DeleteProductCommand(product.Id), default));
        Assert.StartsWith("Produkti ka ende 4 copë", In("sq", () => Tr.Message(ex.Message)));
        batch.QuantityOnHand = 0;
        await t.Db.SaveChangesAsync();
        await delete.Handle(new DeleteProductCommand(product.Id), default);
        Assert.True(product.IsDeleted);
    }

    [Fact]
    public async Task Second_active_installment_plan_on_an_invoice_is_refused()
    {
        using var t = new TestDb();
        var p = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(p.Id, 100);
        t.Db.InstallmentPlans.Add(new InstallmentPlan { InvoiceId = invoice.Id, PatientId = p.Id, TotalAmount = 50 });
        await t.Db.SaveChangesAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateInstallmentPlanCommandHandler(t.Db, t.Facility)
            .Handle(new CreateInstallmentPlanCommand(null, invoice.Id, null, []), default));
        Assert.Contains("active installment plan", ex.Message);
    }

    [Fact]
    public void Amounts_dates_and_lengths_are_checked()
    {
        AddPaymentCommand Pay(decimal amount, DateTime? date = null) => new(null, 1, amount, "Cash", null, date);
        var pay = new AddPaymentCommandValidator();
        Assert.True(pay.Validate(Pay(10.50m)).IsValid);
        Assert.False(pay.Validate(Pay(10.505m)).IsValid);
        Assert.False(pay.Validate(Pay(0)).IsValid);
        Assert.False(pay.Validate(Pay(10, DateTime.UtcNow.AddDays(5))).IsValid);

        var visit = new CreateVisitCommandValidator();
        CreateVisitCommand V(string? complaint, DateTime? date = null) => new(null, 1, null, date, complaint, null, null, null, null);
        Assert.True(visit.Validate(V("ok")).IsValid);
        Assert.False(visit.Validate(V(new string('x', 2001))).IsValid);
        Assert.False(visit.Validate(V("ok", DateTime.UtcNow.AddDays(5))).IsValid);

        var batch = new CreateStockBatchCommandValidator();
        Assert.True(batch.Validate(new CreateStockBatchCommand(1, "A", DateTime.UtcNow.AddMonths(3), 5, 1m)).IsValid);
        Assert.False(batch.Validate(new CreateStockBatchCommand(1, "A", DateTime.UtcNow.AddDays(-2), 5, 1m)).IsValid);
        Assert.False(batch.Validate(new CreateStockBatchCommand(1, "A", null, 5, -1m)).IsValid);
    }

    [Fact]
    public void Messages_with_values_and_field_names_are_translated()
    {
        Assert.Equal("Pagesa prej 50.00 është më e madhe se borxhi i mbetur prej 20.00.",
            In("sq", () => Tr.Message("Payment amount 50.00 exceeds the outstanding balance 20.00.")));
        Assert.Equal("Shtrati A1 nuk është i lirë (Në pastrim).", In("sq", () => Tr.Message("Bed A1 is Cleaning.")));
        Assert.Equal("Bed A1 is Cleaning.", In("en", () => Tr.Message("Bed A1 is Cleaning.")));

        new ServiceCollection().AddApplication();
        var v = new CreatePatientCommandValidator();
        string First() => v.Validate(new CreatePatientCommand("M1", "", null, Gender.Male, null, null, null, null, null, null, null, null, null, null, null, null)).Errors[0].ErrorMessage;
        Assert.Contains("Emri i plotë", In("sq", First));
        Assert.Contains("Full Name", In("en", First));
    }
}
