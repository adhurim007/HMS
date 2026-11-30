using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Dashboard;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class RoleDashboardTests
{
    private static GetRoleDashboardQueryHandler Handler(TestDb t) => new(t.Db, t.User, t.Facility, t.Clock);

    [Fact]
    public async Task Users_only_get_dashboards_for_their_roles()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Doctor);
        t.User.Roles.Add(SystemRoles.Nurse);

        Assert.Equal(["doctor", "nurse"], GetRoleDashboardQueryHandler.AvailableFor(t.User));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => Handler(t).Handle(new GetRoleDashboardQuery("finance"), default));

        var dto = await Handler(t).Handle(new GetRoleDashboardQuery(null), default);
        Assert.Equal("doctor", dto.Role); // default = first available
    }

    [Fact]
    public async Task Management_reports_month_to_date_revenue_with_30_day_series()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.HospitalAdmin);
        var patient = await t.AddPatientAsync();
        var invoice = await t.AddInvoiceAsync(patient.Id, 500m);
        t.Db.Payments.AddRange(
            new Payment { InvoiceId = invoice.Id, Amount = 100m, PaymentDate = t.Clock.UtcNow, Method = "Cash" },
            new Payment { InvoiceId = invoice.Id, Amount = 50m, PaymentDate = t.Clock.UtcNow.AddDays(-2), Method = "Card" });
        t.Db.Visits.Add(new Visit { PatientId = patient.Id, VisitDate = t.Clock.UtcNow });
        await t.Db.SaveChangesAsync();

        var dto = await Handler(t).Handle(new GetRoleDashboardQuery("management"), default);

        Assert.Equal(150m, dto.Kpis.Single(k => k.Key == "revenueMtd").Value);
        var revenue = dto.Charts.Single(c => c.Key == "revenue30");
        Assert.Equal(30, revenue.Labels.Count);
        Assert.Equal(100m, revenue.Series[0].Values[^1]);   // today is the last bucket
        Assert.Equal(1m, dto.Charts.Single(c => c.Key == "visits30").Series[0].Values[^1]);
        var byMethod = dto.Charts.Single(c => c.Key == "revenueByMethod");
        Assert.Equal(["Cash", "Card"], byMethod.Labels);
    }

    [Fact]
    public async Task Finance_ages_outstanding_balances()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Finance);
        var patient = await t.AddPatientAsync();
        t.Db.Invoices.AddRange(
            new Invoice { InvoiceNumber = "A", PatientId = patient.Id, InvoiceDate = t.Clock.UtcNow.AddDays(-5), TotalAmount = 100, PaidAmount = 40, Status = InvoiceStatus.PartiallyPaid },
            new Invoice { InvoiceNumber = "B", PatientId = patient.Id, InvoiceDate = t.Clock.UtcNow.AddDays(-100), TotalAmount = 70, Status = InvoiceStatus.Unpaid },
            new Invoice { InvoiceNumber = "C", PatientId = patient.Id, InvoiceDate = t.Clock.UtcNow.AddDays(-50), TotalAmount = 30, PaidAmount = 30, Status = InvoiceStatus.Paid });
        await t.Db.SaveChangesAsync();

        var dto = await Handler(t).Handle(new GetRoleDashboardQuery("finance"), default);

        Assert.Equal(130m, dto.Kpis.Single(k => k.Key == "outstanding").Value);
        Assert.Equal([60m, 0m, 0m, 70m], dto.Charts.Single(c => c.Key == "aging").Series[0].Values);
        Assert.Equal("B", dto.Lists.Single().Rows[0].Secondary); // largest unpaid first
    }

    [Fact]
    public async Task Nurse_watch_list_puts_highest_news2_first()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Nurse);
        var ward = new Ward { FacilityId = 1, Name = "Ward A" };
        t.Db.Wards.Add(ward);
        await t.Db.SaveChangesAsync();
        var bed1 = new Bed { WardId = ward.Id, Code = "1", Status = BedStatus.Occupied };
        var bed2 = new Bed { WardId = ward.Id, Code = "2", Status = BedStatus.Occupied };
        t.Db.Beds.AddRange(bed1, bed2);
        await t.Db.SaveChangesAsync();

        var stable = await t.AddPatientAsync("Stable");
        var sick = await t.AddPatientAsync("Sick");
        var admitted = t.Clock.UtcNow.AddHours(-12);
        t.Db.Admissions.AddRange(
            new Admission { PatientId = stable.Id, FacilityId = 1, WardId = ward.Id, BedId = bed1.Id, AdmittedAt = admitted },
            new Admission { PatientId = sick.Id, FacilityId = 1, WardId = ward.Id, BedId = bed2.Id, AdmittedAt = admitted });
        t.Db.VitalSigns.AddRange(
            new VitalSigns { PatientId = stable.Id, RecordedAt = t.Clock.UtcNow.AddHours(-1), News2Score = 1, News2Risk = News2Risk.Low },
            new VitalSigns { PatientId = sick.Id, RecordedAt = t.Clock.UtcNow.AddHours(-10), News2Score = 8, News2Risk = News2Risk.High });
        await t.Db.SaveChangesAsync();

        var dto = await Handler(t).Handle(new GetRoleDashboardQuery("nurse"), default);

        Assert.Equal(1m, dto.Kpis.Single(k => k.Key == "atRisk").Value);
        Assert.Equal(1m, dto.Kpis.Single(k => k.Key == "overdue").Value);   // sick patient: last obs 10 h ago
        var watch = dto.Lists.Single(l => l.Key == "watchlist").Rows;
        Assert.Equal("Sick", watch[0].Primary);
        Assert.Equal("critical", watch[0].BadgeTone);
        Assert.Equal("Ward A · 2", watch[0].Secondary);
    }

    [Fact]
    public async Task Doctor_dashboard_uses_the_linked_staff_profile()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Doctor);
        var me = new StaffMember { FullName = "Dr. Me", StaffType = StaffType.Doctor, UserId = t.User.UserId };
        var other = new StaffMember { FullName = "Dr. Other", StaffType = StaffType.Doctor };
        t.Db.StaffMembers.AddRange(me, other);
        await t.Db.SaveChangesAsync();
        var patient = await t.AddPatientAsync("Arben");
        var today = t.Clock.UtcNow.Date; // FakeClock uses UTC as the local zone
        t.Db.Appointments.AddRange(
            new Appointment { PatientId = patient.Id, DoctorId = me.Id, ScheduledStart = today.AddHours(9), Status = AppointmentStatus.Confirmed },
            new Appointment { PatientId = patient.Id, DoctorId = other.Id, ScheduledStart = today.AddHours(10), Status = AppointmentStatus.Confirmed });
        t.Db.Visits.Add(new Visit { PatientId = patient.Id, DoctorId = me.Id, VisitDate = t.Clock.UtcNow, Diagnosis = "Hypertension" });
        await t.Db.SaveChangesAsync();

        var dto = await Handler(t).Handle(new GetRoleDashboardQuery("doctor"), default);

        Assert.Equal(1m, dto.Kpis.Single(k => k.Key == "apptToday").Value);
        Assert.Equal("Arben", dto.Lists.Single(l => l.Key == "schedule").Rows.Single().Primary);
        Assert.Equal(["Hypertension"], dto.Charts.Single(c => c.Key == "topDiagnoses").Labels);
    }

    [Fact]
    public async Task Reception_lists_late_and_upcoming_arrivals()
    {
        using var t = new TestDb();
        t.User.Roles.Add(SystemRoles.Reception);
        var late = await t.AddPatientAsync("Late");
        var next = await t.AddPatientAsync("Next");
        var done = await t.AddPatientAsync("Done");
        var now = t.Clock.UtcNow; // FakeClock: local zone = UTC, 10:00
        t.Db.Appointments.AddRange(
            new Appointment { PatientId = late.Id, ScheduledStart = now.AddHours(-2), Status = AppointmentStatus.Pending },
            new Appointment { PatientId = next.Id, ScheduledStart = now.AddHours(1), Status = AppointmentStatus.Confirmed },
            new Appointment { PatientId = done.Id, ScheduledStart = now.AddHours(-1), Status = AppointmentStatus.Completed });
        await t.Db.SaveChangesAsync();

        var dto = await Handler(t).Handle(new GetRoleDashboardQuery("reception"), default);

        var rows = dto.Lists.Single().Rows;
        Assert.Equal(["Late", "Next"], rows.Select(r => r.Primary).ToArray());
        Assert.Equal("Late", rows[0].Badge);
        Assert.Equal(1m, dto.Kpis.Single(k => k.Key == "late").Value);
    }
}
