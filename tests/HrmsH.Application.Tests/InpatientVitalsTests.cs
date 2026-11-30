using HrmsH.Application.Clinical;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Inpatient;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class News2CalculatorTests
{
    [Fact]
    public void Healthy_adult_scores_zero()
    {
        var r = News2Calculator.Calculate(16, 98, false, 37.0m, 120, 70, Consciousness.Alert)!;
        Assert.Equal(0, r.Score);
        Assert.Equal(News2Risk.Low, r.Risk);
    }

    [Fact]
    public void Single_red_parameter_is_low_medium()
    {
        var r = News2Calculator.Calculate(16, 98, false, 37.0m, 120, 70, Consciousness.Voice)!;
        Assert.Equal(3, r.Score);
        Assert.Equal(News2Risk.LowMedium, r.Risk);
    }

    [Fact]
    public void Aggregate_five_is_medium_and_septic_picture_is_high()
    {
        // RR 22 (2) + SpO2 95 (1) + T 38.2 (1) + HR 95 (1) = 5
        Assert.Equal(News2Risk.Medium, News2Calculator.Calculate(22, 95, false, 38.2m, 130, 95, Consciousness.Alert)!.Risk);

        // RR 24 (2) + SpO2 93 (2) + O2 (2) + T 38.5 (1) + SBP 100 (2) + HR 115 (2) = 11
        var septic = News2Calculator.Calculate(24, 93, true, 38.5m, 100, 115, Consciousness.Alert)!;
        Assert.Equal(11, septic.Score);
        Assert.Equal(News2Risk.High, septic.Risk);
    }

    [Theory]
    [InlineData(8, 3)] [InlineData(9, 1)] [InlineData(11, 1)] [InlineData(12, 0)]
    [InlineData(20, 0)] [InlineData(21, 2)] [InlineData(24, 2)] [InlineData(25, 3)]
    public void Respiratory_rate_boundaries(int rr, int expected)
    {
        var r = News2Calculator.Calculate(rr, 98, false, 37m, 120, 70, Consciousness.Alert)!;
        Assert.Equal(expected, r.Parts["RespiratoryRate"]);
    }

    [Fact]
    public void Missing_parameter_gives_no_score()
        => Assert.Null(News2Calculator.Calculate(16, null, false, 37m, 120, 70, Consciousness.Alert));
}

public sealed class InpatientFlowTests
{
    private static async Task<(Ward ward, Bed b1, Bed b2)> SeedWardAsync(TestDb t, decimal rate = 50m)
    {
        var ward = new Ward { FacilityId = 1, Name = "Internal", DailyRate = rate };
        t.Db.Wards.Add(ward);
        await t.Db.SaveChangesAsync();
        var b1 = new Bed { WardId = ward.Id, Code = "101" };
        var b2 = new Bed { WardId = ward.Id, Code = "102" };
        t.Db.Beds.AddRange(b1, b2);
        await t.Db.SaveChangesAsync();
        return (ward, b1, b2);
    }

    [Fact]
    public async Task Admit_transfer_discharge_updates_beds_and_invoices_the_stay()
    {
        using var t = new TestDb();
        var access = new FakeFacilityAccess();
        access.Allowed.Add(1);
        var (_, b1, b2) = await SeedWardAsync(t);
        var patient = await t.AddPatientAsync();

        var admitted = await new AdmitPatientCommandHandler(t.Db, access, t.Clock)
            .Handle(new AdmitPatientCommand(patient.Id, b1.Id, null, "Pneumonia", "J18"), default);
        Assert.Equal(BedStatus.Occupied, (await t.Db.Beds.FindAsync(b1.Id))!.Status);

        // Second admission of the same patient or into an occupied bed is refused.
        var other = await t.AddPatientAsync("Other");
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AdmitPatientCommandHandler(t.Db, access, t.Clock)
            .Handle(new AdmitPatientCommand(patient.Id, b2.Id, null, null, null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AdmitPatientCommandHandler(t.Db, access, t.Clock)
            .Handle(new AdmitPatientCommand(other.Id, b1.Id, null, null, null), default));

        await new TransferPatientCommandHandler(t.Db, access, t.Clock)
            .Handle(new TransferPatientCommand(admitted.Id, b2.Id, "Isolation"), default);
        Assert.Equal(BedStatus.Cleaning, (await t.Db.Beds.FindAsync(b1.Id))!.Status);
        Assert.Equal(BedStatus.Occupied, (await t.Db.Beds.FindAsync(b2.Id))!.Status);
        Assert.Equal(2, await t.Db.BedMovements.CountAsync());

        t.Clock.UtcNow = t.Clock.UtcNow.AddDays(3);
        var discharged = await new DischargePatientCommandHandler(t.Db, t.Clock)
            .Handle(new DischargePatientCommand(admitted.Id, DischargeDisposition.Home, "Recovered", CreateStayInvoice: true), default);

        Assert.Equal(AdmissionStatus.Discharged, discharged.Status);
        Assert.Equal(BedStatus.Cleaning, (await t.Db.Beds.FindAsync(b2.Id))!.Status);
        var invoice = await t.Db.Invoices.Include(i => i.Items).SingleAsync(i => i.Id == discharged.StayInvoiceId);
        Assert.Equal(150m, invoice.TotalAmount);                 // 3 nights x 50
        Assert.StartsWith("INV-", invoice.InvoiceNumber);
        Assert.Contains("3 nights", invoice.Items.Single().Description);
    }

    [Fact]
    public async Task Cannot_admit_into_a_ward_of_an_inaccessible_facility()
    {
        using var t = new TestDb();
        var (_, b1, _) = await SeedWardAsync(t);
        var patient = await t.AddPatientAsync();
        var noAccess = new FakeFacilityAccess(); // facility 1 not allowed

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new AdmitPatientCommandHandler(t.Db, noAccess, t.Clock)
            .Handle(new AdmitPatientCommand(patient.Id, b1.Id, null, null, null), default));
    }

    [Fact]
    public async Task Bed_board_shows_occupant_with_latest_news2_and_occupancy()
    {
        using var t = new TestDb();
        var access = new FakeFacilityAccess();
        access.Allowed.Add(1);
        var (_, b1, _) = await SeedWardAsync(t);
        var patient = await t.AddPatientAsync("Drita");
        await new AdmitPatientCommandHandler(t.Db, access, t.Clock)
            .Handle(new AdmitPatientCommand(patient.Id, b1.Id, null, null, null), default);

        t.Clock.UtcNow = t.Clock.UtcNow.AddHours(1);
        await new RecordVitalSignsCommandHandler(t.Db, t.User, t.Clock).Handle(new RecordVitalSignsCommand(
            patient.Id, null, null, null, 24, 93, true, 38.5m, 100, 60, 115, Consciousness.Alert,
            null, null, null, null, null), default);

        var board = await new GetBedBoardQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetBedBoardQuery(null), default);
        Assert.Equal(50, board.OccupancyPercent);
        var occupant = board.Wards.Single().Beds.Single(b => b.Id == b1.Id).Occupant!;
        Assert.Equal("Drita", occupant.PatientName);
        Assert.Equal(11, occupant.LatestNews2);
        Assert.Equal(News2Risk.High, occupant.LatestNews2Risk);
    }
}

public sealed class VitalSignsTests
{
    [Fact]
    public async Task Recording_computes_news2_links_admission_and_bmi()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var admission = new Admission { PatientId = patient.Id, FacilityId = 1, WardId = 1, BedId = 1, AdmittedAt = t.Clock.UtcNow };
        t.Db.Admissions.Add(admission);
        await t.Db.SaveChangesAsync();

        var dto = await new RecordVitalSignsCommandHandler(t.Db, t.User, t.Clock).Handle(new RecordVitalSignsCommand(
            patient.Id, null, null, null, 16, 98, false, 37.0m, 120, 80, 70, Consciousness.Alert,
            80m, 180m, 2, null, "ok"), default);

        Assert.Equal(0, dto.News2Score);
        Assert.Equal(admission.Id, dto.AdmissionId);
        Assert.Equal(24.7m, dto.Bmi);
    }

    [Fact]
    public void Validator_rejects_implausible_values()
    {
        var v = new RecordVitalSignsCommandValidator();
        RecordVitalSignsCommand Cmd(decimal? temp = 37m, int? sbp = 120, int? dbp = 80) => new(
            1, null, null, null, 16, 98, false, temp, sbp, dbp, 70, Consciousness.Alert, null, null, null, null, null);

        Assert.True(v.Validate(Cmd()).IsValid);
        Assert.False(v.Validate(Cmd(temp: 370m)).IsValid);        // typo for 37.0
        Assert.False(v.Validate(Cmd(sbp: 80, dbp: 90)).IsValid);   // systolic below diastolic
        Assert.False(v.Validate(new RecordVitalSignsCommand(1, null, null, null, null, null, false, null, null, null, null,
            Consciousness.Alert, null, null, null, null, null)).IsValid); // nothing measured
    }

    [Fact]
    public async Task Vitals_and_admissions_of_other_hospitals_are_hidden()
    {
        using var t = new TestDb();
        using var system = t.ContextFor(new FakeCurrentUser { UserId = null });
        var foreign = new Patient { HospitalId = 99, FullName = "Foreign", MedicalRecordNumber = "F1" };
        system.Patients.Add(foreign);
        await system.SaveChangesAsync();
        system.VitalSigns.Add(new VitalSigns { PatientId = foreign.Id, RecordedAt = DateTime.UtcNow, HeartRate = 80 });
        system.Admissions.Add(new Admission { PatientId = foreign.Id, FacilityId = 5, WardId = 5, BedId = 5, AdmittedAt = DateTime.UtcNow });
        await system.SaveChangesAsync();

        Assert.Equal(0, await t.Db.VitalSigns.CountAsync());   // t.User belongs to hospital 1
        Assert.Equal(0, await t.Db.Admissions.CountAsync());
    }
}
