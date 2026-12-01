using System.IO.Compression;
using System.Text;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Reports.Center;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Patients;
using HrmsH.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class ReportCenterTests
{
    private static RunReportQueryHandler Handler(TestDb t) => new(t.Db, t.User, t.Clock);

    private static RunReportQuery Q(string key, string? groupBy = null, DateOnly? from = null, DateOnly? to = null) =>
        new(key, from ?? new DateOnly(2026, 11, 1), to ?? new DateOnly(2026, 11, 30), groupBy);

    private static async Task<Invoice> InvoiceAsync(TestDb t, int patientId, DateTime date, InvoiceStatus status, decimal insurer = 0,
        params (string Desc, decimal Total, int? ProductId, int? LabItem, decimal? Cost)[] lines)
    {
        var inv = new Invoice
        {
            InvoiceNumber = "INV-" + Guid.NewGuid().ToString("N")[..6], PatientId = patientId, InvoiceDate = date,
            Status = status, TotalAmount = lines.Sum(l => l.Total), InsurerAmount = insurer
        };
        t.Db.Invoices.Add(inv);
        await t.Db.SaveChangesAsync();
        foreach (var l in lines)
            t.Db.InvoiceItems.Add(new InvoiceItem
            {
                InvoiceId = inv.Id, Description = l.Desc, UnitPrice = l.Total, Quantity = 1, LineTotal = l.Total,
                ProductId = l.ProductId, LaboratoryOrderItemId = l.LabItem, LineCost = l.Cost
            });
        await t.Db.SaveChangesAsync();
        return inv;
    }

    private static Task Pay(TestDb t, Invoice inv, decimal amount, DateTime at, string method = "Cash", int? claimId = null)
    {
        t.Db.Payments.Add(new Payment { InvoiceId = inv.Id, Amount = amount, PaymentDate = at, Method = method, InsuranceClaimId = claimId });
        return t.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Revenue_groups_by_kind_and_ignores_cancelled_and_draft_invoices()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Finance");
        var p = await t.AddPatientAsync();
        var d = new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc);
        await InvoiceAsync(t, p.Id, d, InvoiceStatus.Unpaid, 20, ("Consultation", 30, null, null, null), ("Glucose", 5, null, 7, null), ("Paracetamol", 10, 1, null, 4));
        await InvoiceAsync(t, p.Id, d, InvoiceStatus.Cancelled, 0, ("Consultation", 999, null, null, null));
        await InvoiceAsync(t, p.Id, d, InvoiceStatus.Draft, 0, ("Consultation", 999, null, null, null));
        await InvoiceAsync(t, p.Id, d.AddMonths(1), InvoiceStatus.Paid, 0, ("Outside period", 50, null, null, null));

        var r = await Handler(t).Handle(Q("revenue", "category"), default);
        Assert.Equal(45m, r.Totals!["billed"]);
        Assert.Equal(30m, r.Rows.Single(x => (string)x["group"]! == "Services")["billed"]);
        Assert.Equal(5m, r.Rows.Single(x => (string)x["group"]! == "Laboratory")["billed"]);
        Assert.Equal(10m, r.Rows.Single(x => (string)x["group"]! == "Pharmacy")["billed"]);
        Assert.Contains(r.Kpis, k => k.Label == "Insurers' share" && k.Value.StartsWith("20,00"));

        var byDay = await Handler(t).Handle(Q("revenue", "day"), default);
        Assert.Equal(30, byDay.Rows.Count);                                  // every day of November, empty days included
        Assert.Equal(45m, byDay.Rows.Single(x => (string)x["group"]! == "10.11.2026")["billed"]);
    }

    [Fact]
    public async Task Receivables_count_only_the_patient_share_still_open_at_the_chosen_day()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Finance");
        var p = await t.AddPatientAsync("Owing Patient");
        var old = await InvoiceAsync(t, p.Id, new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), InvoiceStatus.PartiallyPaid, 0, ("Surgery", 200, null, null, null));
        await Pay(t, old, 50, new DateTime(2026, 8, 2, 0, 0, 0, DateTimeKind.Utc));
        var recent = await InvoiceAsync(t, p.Id, new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc), InvoiceStatus.Unpaid, 70, ("Check-up", 100, null, null, null));
        await Pay(t, recent, 70, new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc), "Insurer", claimId: 1);   // insurer money: not the patient's
        await Pay(t, recent, 30, new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc));                            // after the as-of day

        var r = await Handler(t).Handle(Q("receivables-aging"), default);
        var row = Assert.Single(r.Rows);
        Assert.Equal(30m, row["d0"]);       // 100 − 70 insurer share; the December payment does not count yet
        Assert.Equal(150m, row["d90"]);     // 200 − 50, invoice from August
        Assert.Equal(180m, row["total"]);
    }

    [Fact]
    public async Task Collections_split_patients_and_insurers()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Finance");
        var p = await t.AddPatientAsync();
        var inv = await InvoiceAsync(t, p.Id, new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc), InvoiceStatus.Paid, 0, ("Visit", 100, null, null, null));
        await Pay(t, inv, 40, new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc));
        await Pay(t, inv, 25, new DateTime(2026, 11, 4, 10, 0, 0, DateTimeKind.Utc), "Card");
        await Pay(t, inv, 35, new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc), "Transfer", claimId: 9);

        var r = await Handler(t).Handle(Q("collections", "method"), default);
        Assert.Equal(100m, r.Totals!["amount"]);
        Assert.Equal(35m, r.Totals["insurers"]);
        Assert.Equal(35m, r.Rows.Single(x => (string)x["group"]! == "Insurer transfer")["amount"]);
    }

    [Fact]
    public async Task Morbidity_counts_coded_visits_by_sex_and_age_group()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Doctor");
        var child = new Patient { HospitalId = 1, FullName = "Child", MedicalRecordNumber = "C1", Gender = Gender.Female, DateOfBirth = new DateTime(2020, 1, 1) };
        var adult = new Patient { HospitalId = 1, FullName = "Adult", MedicalRecordNumber = "A1", Gender = Gender.Male, DateOfBirth = new DateTime(1950, 1, 1) };
        t.Db.Patients.AddRange(child, adult);
        t.Db.Icd10Codes.Add(new HrmsH.Domain.Clinical.Icd10Code { Code = "J20.9", Title = "Acute bronchitis, unspecified" });
        await t.Db.SaveChangesAsync();
        var d = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);
        t.Db.Visits.AddRange(
            new Visit { PatientId = child.Id, VisitDate = d, DiagnosisCode = "J20.9" },
            new Visit { PatientId = adult.Id, VisitDate = d, DiagnosisCode = "j20.9 " },
            new Visit { PatientId = adult.Id, VisitDate = d });                       // no code
        await t.Db.SaveChangesAsync();

        var r = await Handler(t).Handle(Q("morbidity-icd10"), default);
        var row = Assert.Single(r.Rows);
        Assert.Equal("Acute bronchitis, unspecified", row["diagnosis"]);
        Assert.Equal(2, row["total"]);
        Assert.Equal(1, row["female"]);
        Assert.Equal(1, row["a0"]);
        Assert.Equal(1, row["a65"]);
        Assert.Contains(r.Kpis, k => k.Label == "Without ICD-10 code" && k.Value == "1");
    }

    [Fact]
    public async Task No_show_rate_is_measured_against_attended_appointments()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Reception");
        var p = await t.AddPatientAsync();
        var d = new DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc);
        foreach (var s in new[] { AppointmentStatus.Completed, AppointmentStatus.Completed, AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.Cancelled })
            t.Db.Appointments.Add(new Appointment { PatientId = p.Id, ScheduledStart = d, Status = s });
        await t.Db.SaveChangesAsync();

        var r = await Handler(t).Handle(Q("appointments"), default);
        Assert.Equal(25.0m, r.Totals!["noShowRate"]);   // 1 / (1 + 3)
        Assert.Equal(5, r.Totals["booked"]);
    }

    [Fact]
    public async Task Reports_respect_roles_and_the_period_limit()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Doctor");
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => Handler(t).Handle(Q("revenue"), default));
        var catalog = await new GetReportCatalogQueryHandler(t.User).Handle(new GetReportCatalogQuery(), default);
        Assert.DoesNotContain(catalog, c => c.Category == "Finance");
        Assert.Contains(catalog, c => c.Key == "morbidity-icd10");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(t).Handle(Q("morbidity-icd10", from: new DateOnly(2025, 1, 1), to: new DateOnly(2026, 11, 30)), default));
        await Assert.ThrowsAsync<NotFoundException>(() => Handler(t).Handle(Q("nope"), default));
    }

    [Fact]
    public async Task Payments_of_another_hospital_are_invisible()
    {
        using var t = new TestDb();
        var super = new FakeCurrentUser { IsSuperAdmin = true, HospitalId = null };
        using (var admin = t.ContextFor(super))
        {
            var foreign = new Patient { HospitalId = 2, FullName = "Elsewhere", MedicalRecordNumber = "X9" };
            admin.Patients.Add(foreign);
            await admin.SaveChangesAsync();
            var inv = new Invoice { InvoiceNumber = "INV-X", PatientId = foreign.Id, TotalAmount = 80 };
            admin.Invoices.Add(inv);
            await admin.SaveChangesAsync();
            admin.Payments.Add(new Payment { InvoiceId = inv.Id, Amount = 80, PaymentDate = t.Clock.UtcNow });
            await admin.SaveChangesAsync();
            Assert.Equal(1, await admin.Payments.CountAsync());
        }
        Assert.Equal(0, await t.Db.Payments.CountAsync());   // user of hospital 1
    }

    [Fact]
    public async Task Reports_export_to_a_real_xlsx_workbook_and_to_pdf()
    {
        using var t = new TestDb();
        t.User.Roles.Add("Finance");
        var p = await t.AddPatientAsync();
        await InvoiceAsync(t, p.Id, new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc), InvoiceStatus.Unpaid, 0,
            ("Consultation <A&B>", 30, null, null, null));
        var report = await Handler(t).Handle(Q("revenue", "item"), default);

        var xlsx = new ReportExporter().ToXlsx(report);
        using var zip = new ZipArchive(new MemoryStream(xlsx));
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        Assert.Contains("Consultation &lt;A&amp;B&gt;", sheet);      // escaped text
        Assert.Contains("<v>30</v>", sheet);                         // numbers stay numbers
        Assert.Contains("<autoFilter", sheet);

        var pdf = new ReportExporter().ToPdf(report, new DocumentHeader("Spitali", "Prishtinë", null));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Z_report_shows_the_cash_count_and_every_payment()
    {
        var s = new CashRegisterSessionDto
        {
            Id = 12, OpenedByName = "cashier", OpenedAt = new DateTime(2026, 11, 30, 7, 0, 0, DateTimeKind.Utc), OpeningBalance = 50,
            Status = CashRegisterSessionStatus.Closed, ClosedAt = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc), ClosedByName = "cashier",
            TotalCollected = 120, CashCollected = 80, ExpectedCash = 130, CountedCash = 125, Difference = -5, PaymentsCount = 2,
            ByMethod = [new CashRegisterMethodTotalDto { Method = "Cash", Count = 1, Amount = 80 }, new CashRegisterMethodTotalDto { Method = "Card", Count = 1, Amount = 40 }],
            Payments =
            [
                new CashRegisterPaymentDto { Id = 1, InvoiceNumber = "INV-1", PatientName = "A", Amount = 80, Method = "Cash", PaymentDate = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc) },
                new CashRegisterPaymentDto { Id = 2, InvoiceNumber = "INV-2", PatientName = "B", Amount = 40, Method = "Card", PaymentDate = new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc) },
            ]
        };
        var r = GetCashRegisterZReportQueryHandler.Build(s, TimeZoneInfo.Utc, DateTime.UtcNow, "cashier");
        Assert.StartsWith("Z report", r.Title);
        Assert.Equal("INV-2", r.Rows[0]["invoice"]);                 // chronological
        Assert.Contains(r.Kpis, k => k.Label == "Difference" && k.Hint == "shortage");
        Assert.Contains(r.Kpis, k => k.Label == "Card");
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(new ReportExporter().ToPdf(r, new DocumentHeader("H", null, null)), 0, 4));
    }
}
