using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Clinical;
using HrmsH.Application.Inpatient;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using HrmsH.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class Icd10Tests
{
    private static async Task SeedAsync(TestDb t)
    {
        t.Db.Icd10Codes.AddRange(
            new Icd10Code { Code = "J18.9", Title = "Pneumonia, unspecified" },
            new Icd10Code { Code = "J18", Title = "Pneumonia, organism unspecified" },
            new Icd10Code { Code = "I10", Title = "Essential (primary) hypertension" });
        await t.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Search_matches_codes_first_then_titles()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        var handler = new SearchIcd10QueryHandler(t.Db);

        Assert.Equal(["J18", "J18.9"], (await handler.Handle(new SearchIcd10Query("j18"), default)).Select(c => c.Code).ToArray());
        Assert.Equal("I10", (await handler.Handle(new SearchIcd10Query("hypertension"), default)).Single().Code);
    }

    [Fact]
    public async Task Validate_normalises_and_rejects_unknown_codes()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        Assert.Equal("J18.9", await Icd10.ValidateAsync(t.Db, " j18.9 ", default));
        Assert.Null(await Icd10.ValidateAsync(t.Db, "  ", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Icd10.ValidateAsync(t.Db, "Z99.9", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Icd10.ValidateAsync(t.Db, "not-a-code", default));
    }

    [Fact]
    public async Task Import_adds_updates_and_skips_bad_lines()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        var csv = "code;title;local\nI10;Essential hypertension;Hipertension esencial\nK35.8;Acute appendicitis, other;\nbad line\n";
        var result = await new ImportIcd10CommandHandler(t.Db).Handle(new ImportIcd10Command(csv), default);

        Assert.Equal(new Icd10ImportResult(1, 1, 2), result);
        Assert.Equal("Hipertension esencial", (await t.Db.Icd10Codes.FindAsync("I10"))!.LocalTitle);
        Assert.NotNull(await t.Db.Icd10Codes.FindAsync("K35.8"));
    }
}

public sealed class MarTests
{
    private static async Task<Admission> AdmitAsync(TestDb t)
    {
        var p = await t.AddPatientAsync("Inpatient");
        var a = new Admission { PatientId = p.Id, FacilityId = 1, WardId = 1, BedId = 1, AdmittedAt = t.Clock.UtcNow.AddDays(-1) };
        t.Db.Admissions.Add(a);
        await t.Db.SaveChangesAsync();
        return a;
    }

    [Fact]
    public void Schedule_slots_respect_order_window_and_states()
    {
        var day = new DateTime(2026, 11, 30);
        var order = new MedicationOrder { ScheduleTimes = "08:00,20:00", StartAt = day.AddHours(9), Status = MedicationOrderStatus.Active };

        var slots = MarSchedule.SlotsOn(order, day, TimeZoneInfo.Utc).ToList();
        Assert.Equal([day.AddHours(20)], slots);                   // 08:00 is before the order started

        var now = day.AddHours(10);
        Assert.Equal("Overdue", MarSchedule.SlotState(day.AddHours(8), now, null));
        Assert.Equal("Due", MarSchedule.SlotState(day.AddHours(10).AddMinutes(30), now, null));
        Assert.Equal("Upcoming", MarSchedule.SlotState(day.AddHours(20), now, null));
        Assert.Throws<InvalidOperationException>(() => MarSchedule.ParseTimes("8am"));
    }

    [Fact]
    public async Task Doses_are_charted_once_and_only_when_due()
    {
        using var t = new TestDb();                    // clock: 30.11 10:00 UTC
        var admission = await AdmitAsync(t);
        var order = await new CreateMedicationOrderCommandHandler(t.Db, t.User, t.Clock).Handle(new CreateMedicationOrderCommand(
            admission.Id, null, "Ceftriaxone", "1 g", MedicationRoute.Intravenous, "20:00, 09:30", false, null,
            t.Clock.UtcNow.AddDays(-1), null), default);
        Assert.Equal("09:30,20:00", order.ScheduleTimes);   // normalised and sorted

        var chart = new RecordAdministrationCommandHandler(t.Db, t.User, t.Clock);
        var today = t.Clock.UtcNow.Date;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // 20:00 is not due yet
            chart.Handle(new RecordAdministrationCommand(order.Id, today.AddHours(20), AdministrationStatus.Given, null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // not a scheduled time
            chart.Handle(new RecordAdministrationCommand(order.Id, today.AddHours(9), AdministrationStatus.Given, null), default));

        var given = await chart.Handle(new RecordAdministrationCommand(order.Id, today.AddHours(9.5), AdministrationStatus.Given, null), default);
        Assert.Equal("Given", given.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // already charted
            chart.Handle(new RecordAdministrationCommand(order.Id, today.AddHours(9.5), AdministrationStatus.Given, null), default));

        var mar = await new GetMarQueryHandler(t.Db, t.Clock).Handle(new GetMarQuery(admission.Id, null), default);
        var states = mar.Orders.Single().Slots.Select(s => s.State).ToArray();
        Assert.Equal(["Given", "Upcoming"], states);
        Assert.Equal(0, mar.OverdueCount);
    }

    [Fact]
    public void Refused_or_held_dose_needs_a_reason()
    {
        var v = new RecordAdministrationCommandValidator();
        Assert.False(v.Validate(new RecordAdministrationCommand(1, DateTime.UtcNow, AdministrationStatus.Refused, null)).IsValid);
        Assert.True(v.Validate(new RecordAdministrationCommand(1, DateTime.UtcNow, AdministrationStatus.Refused, "Patient asleep")).IsValid);
    }

    [Fact]
    public async Task Discharge_completes_orders_stores_icd_codes_and_closes_the_record()
    {
        using var t = new TestDb();
        t.Db.Icd10Codes.Add(new Icd10Code { Code = "J18.9", Title = "Pneumonia, unspecified" });
        var ward = new Ward { FacilityId = 1, Name = "INT" };
        t.Db.Wards.Add(ward);
        await t.Db.SaveChangesAsync();
        var bed = new Bed { WardId = ward.Id, Code = "1", Status = BedStatus.Occupied };
        t.Db.Beds.Add(bed);
        var p = await t.AddPatientAsync();
        var admission = new Admission { PatientId = p.Id, FacilityId = 1, WardId = ward.Id, BedId = bed.Id, AdmittedAt = t.Clock.UtcNow.AddDays(-2) };
        t.Db.Admissions.Add(admission);
        await t.Db.SaveChangesAsync();
        await new CreateMedicationOrderCommandHandler(t.Db, t.User, t.Clock).Handle(new CreateMedicationOrderCommand(
            admission.Id, null, "Paracetamol", "1 g", MedicationRoute.Oral, null, true, "max 4 g/day", null, null), default);

        await new DischargePatientCommandHandler(t.Db, t.Clock).Handle(new DischargePatientCommand(
            admission.Id, DischargeDisposition.Home, "Improved on antibiotics", false, null, "j18.9", "Control in 7 days"), default);

        var saved = await t.Db.Admissions.SingleAsync();
        Assert.Equal("J18.9", saved.DischargeDiagnosisCode);
        Assert.Equal("Control in 7 days", saved.FollowUpInstructions);
        Assert.Equal(MedicationOrderStatus.Completed, (await t.Db.MedicationOrders.SingleAsync()).Status);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new AddNursingNoteCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new AddNursingNoteCommand(admission.Id, NursingNoteCategory.Care, "late note"), default));
    }

    [Fact]
    public async Task Care_records_of_other_hospitals_are_hidden()
    {
        using var t = new TestDb();
        using var system = t.ContextFor(new FakeCurrentUser { UserId = null });
        var foreign = new Patient { HospitalId = 42, FullName = "Foreign", MedicalRecordNumber = "F-1" };
        system.Patients.Add(foreign);
        await system.SaveChangesAsync();
        var adm = new Admission { PatientId = foreign.Id, FacilityId = 9, WardId = 9, BedId = 9, AdmittedAt = DateTime.UtcNow };
        system.Admissions.Add(adm);
        await system.SaveChangesAsync();
        var order = new MedicationOrder { AdmissionId = adm.Id, DrugName = "X", Dose = "1", StartAt = DateTime.UtcNow, IsPrn = true };
        system.MedicationOrders.Add(order);
        system.NursingNotes.Add(new NursingNote { AdmissionId = adm.Id, Text = "secret", WrittenAt = DateTime.UtcNow });
        await system.SaveChangesAsync();
        system.MedicationAdministrations.Add(new MedicationAdministration { MedicationOrderId = order.Id, RecordedAt = DateTime.UtcNow });
        await system.SaveChangesAsync();

        Assert.Equal(0, await t.Db.MedicationOrders.CountAsync());
        Assert.Equal(0, await t.Db.MedicationAdministrations.CountAsync());
        Assert.Equal(0, await t.Db.NursingNotes.CountAsync());
    }

    [Fact]
    public void Discharge_letter_renders_as_pdf()
    {
        var pdf = new QuestPdfDischargeLetterRenderer().RenderDischargeLetter(new DischargeLetterModel(
            new DocumentHeader("Spitali", "Prishtinë", "Interne"),
            new DocumentPatient("Arta Krasniqi", "MRN-1", null, new DateTime(1960, 3, 1)),
            "Female", 7, "Internal medicine · bed INT-2", "Dr. Gashi",
            new DateTime(2026, 11, 25, 10, 0, 0), new DateTime(2026, 11, 30, 11, 0, 0), 5,
            "Fever and cough", "Pneumonia", "J18.9", "Community-acquired pneumonia", "J18.9",
            "Treated with ceftriaxone; afebrile from day 3.", "Discharged home", "Control in 7 days; chest X-ray in 6 weeks.",
            "Penicillin", "BP 125/80 mmHg · HR 76/min · NEWS2 0 (30.11.2026 08:00)",
            [new DischargeMedicationLine("Ceftriaxone", "1 g", "Intravenous", "08:00,20:00", "25.11 – 30.11", "Completed")],
            [new DischargeLabLine(new DateTime(2026, 11, 25, 12, 0, 0), "CRP", "120", "mg/L", "< 5", Domain.Diagnostics.LaboratoryResultFlag.High)],
            IsDraft: false, DateTime.Now, "doctor"));

        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
