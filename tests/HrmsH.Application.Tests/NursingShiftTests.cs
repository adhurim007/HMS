using HrmsH.Application.Inpatient;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using Xunit;

namespace HrmsH.Application.Tests;

public class NursingShiftTests
{
    // The test clock is 2026-11-30 10:00 UTC and the clinic zone is UTC: the morning shift (07–15).
    private static async Task<Admission> SeedAsync(TestDb t)
    {
        var p = await t.AddPatientAsync("Drita Krasniqi");
        p.DateOfBirth = new DateTime(1950, 12, 15);
        var ward = new Ward { FacilityId = 1, Name = "Interne" };
        t.Db.Wards.Add(ward);
        await t.Db.SaveChangesAsync();
        var bed = new Bed { WardId = ward.Id, Code = "4", Status = BedStatus.Occupied };
        t.Db.Beds.Add(bed);
        await t.Db.SaveChangesAsync();
        var a = new Admission
        {
            PatientId = p.Id, FacilityId = 1, WardId = ward.Id, BedId = bed.Id,
            AdmittedAt = t.Clock.UtcNow.AddDays(-2), AdmittingDiagnosis = "Pneumoni", AdmittingDiagnosisCode = "J18.9"
        };
        t.Db.Admissions.Add(a);
        t.Db.PatientAllergies.Add(new PatientAllergy { PatientId = p.Id, Substance = "Penicilinë" });
        await t.Db.SaveChangesAsync();

        var order = new MedicationOrder
        {
            AdmissionId = a.Id, DrugName = "Ceftriaxon", Dose = "1 g", Route = MedicationRoute.Intravenous,
            ScheduleTimes = "08:00,14:00,20:00", StartAt = t.Clock.UtcNow.AddDays(-2), Status = MedicationOrderStatus.Active
        };
        t.Db.MedicationOrders.Add(order);
        await t.Db.SaveChangesAsync();
        // 08:00 was refused; 14:00 still upcoming.
        t.Db.MedicationAdministrations.Add(new MedicationAdministration
        {
            MedicationOrderId = order.Id, ScheduledFor = new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc),
            RecordedAt = t.Clock.UtcNow.AddHours(-2), Status = AdministrationStatus.Refused
        });
        t.Db.VitalSigns.Add(new VitalSigns
        {
            PatientId = p.Id, AdmissionId = a.Id, RecordedAt = t.Clock.UtcNow.AddHours(-1),
            SystolicBp = 105, DiastolicBp = 60, HeartRate = 104, RespiratoryRate = 22, SpO2 = 93, Temperature = 38.4m,
            News2Score = 6, News2Risk = News2Risk.Medium
        });
        await t.Db.SaveChangesAsync();
        return a;
    }

    [Fact]
    public void Shifts_follow_the_clinic_clock_and_the_night_belongs_to_the_evening_it_starts()
    {
        Assert.Equal((new DateOnly(2026, 11, 30), ShiftKind.Morning), NursingShifts.Of(new DateTime(2026, 11, 30, 7, 0, 0)));
        Assert.Equal((new DateOnly(2026, 11, 30), ShiftKind.Evening), NursingShifts.Of(new DateTime(2026, 11, 30, 22, 59, 0)));
        Assert.Equal((new DateOnly(2026, 11, 30), ShiftKind.Night), NursingShifts.Of(new DateTime(2026, 11, 30, 23, 30, 0)));
        Assert.Equal((new DateOnly(2026, 11, 29), ShiftKind.Night), NursingShifts.Of(new DateTime(2026, 11, 30, 3, 0, 0)));
        Assert.Equal((new DateTime(2026, 11, 30, 23, 0, 0), new DateTime(2026, 12, 1, 7, 0, 0)),
            NursingShifts.LocalWindow(new DateOnly(2026, 11, 30), ShiftKind.Night));
    }

    [Fact]
    public async Task Board_shows_the_shifts_doses_tasks_and_vitals_per_patient()
    {
        using var t = new TestDb();
        var a = await SeedAsync(t);
        var create = new CreateNursingTaskCommandHandler(t.Db, t.User, t.Clock);
        await create.Handle(new CreateNursingTaskCommand(a.Id, "Kontroll i kateterit", NursingTaskCategory.Care, t.Clock.UtcNow.AddHours(-3)), default);
        await create.Handle(new CreateNursingTaskCommand(a.Id, "Vitalet", NursingTaskCategory.Vitals, t.Clock.UtcNow.AddHours(2), 4), default);
        await create.Handle(new CreateNursingTaskCommand(a.Id, "Nesër", NursingTaskCategory.Other, t.Clock.UtcNow.AddDays(1)), default);

        var board = await new GetShiftBoardQueryHandler(t.Db, t.Facility, t.User, t.Clock).Handle(new GetShiftBoardQuery(), default);

        Assert.Equal(ShiftKind.Morning, board.Shift);
        Assert.True(board.IsCurrent);
        var row = Assert.Single(board.Patients);
        Assert.Equal(75, row.Age);
        Assert.Equal(3, row.DayOfStay);
        Assert.Equal(2, row.MedsScheduled);   // 08:00 and 14:00 fall in 07–15
        Assert.Equal(1, row.MedsNotGiven);
        Assert.Equal(0, row.MedsDue);         // 14:00 is not due yet at 10:00
        Assert.Equal(6, row.News2Score);
        Assert.Equal(1, row.ActiveAllergies);
        Assert.Equal(["Kontroll i kateterit", "Vitalet"], row.Tasks.Select(x => x.Title));
        Assert.True(row.Tasks[0].Overdue);
        Assert.False(row.Tasks[1].Overdue);
    }

    [Fact]
    public async Task A_repeating_task_creates_its_next_occurrence_and_skipping_needs_a_reason()
    {
        using var t = new TestDb();
        var a = await SeedAsync(t);
        var task = await new CreateNursingTaskCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new CreateNursingTaskCommand(a.Id, "Kthim në shtrat", NursingTaskCategory.Care, t.Clock.UtcNow.AddHours(-9), 4), default);

        await new CompleteNursingTaskCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new CompleteNursingTaskCommand(task.Id, NursingTaskStatus.Done), default);

        var open = t.Db.NursingTasks.Single(x => x.Status == NursingTaskStatus.Open);
        // Due 01:00, every 4 h: 05:00 and 09:00 already passed, so the next one is 13:00.
        Assert.Equal(new DateTime(2026, 11, 30, 13, 0, 0, DateTimeKind.Utc), open.DueAt);

        var v = new CompleteNursingTaskCommandValidator();
        Assert.False(v.Validate(new CompleteNursingTaskCommand(open.Id, NursingTaskStatus.Skipped)).IsValid);
        Assert.False(v.Validate(new CompleteNursingTaskCommand(open.Id, NursingTaskStatus.Open)).IsValid);
        Assert.True(v.Validate(new CompleteNursingTaskCommand(open.Id, NursingTaskStatus.Skipped, "Pacienti në radiologji")).IsValid);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateNursingTaskCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new CreateNursingTaskCommand(a.Id, "Shumë larg", NursingTaskCategory.Other, t.Clock.UtcNow.AddDays(30)), default));
    }

    [Fact]
    public async Task Handover_draft_collects_the_record_and_the_next_nurse_confirms_it()
    {
        using var t = new TestDb();
        var a = await SeedAsync(t);
        await new CreateNursingTaskCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new CreateNursingTaskCommand(a.Id, "Hemokultura", NursingTaskCategory.Procedure, t.Clock.UtcNow.AddHours(6)), default);

        var draft = await new GetHandoverDraftQueryHandler(t.Db, t.Clock).Handle(new GetHandoverDraftQuery(a.Id), default);
        Assert.Contains("Drita Krasniqi", draft.Situation);
        Assert.Contains("J18.9", draft.Situation);
        Assert.Contains("Penicilinë", draft.Background);
        Assert.Contains("Ceftriaxon 1 g", draft.Background);
        Assert.Contains("NEWS2 6", draft.Assessment);
        Assert.Contains("Ceftriaxon 08:00", draft.Assessment);      // refused this shift
        Assert.Contains("Hemokultura (16:00)", draft.Recommendation);
        Assert.Contains("Ceftriaxon 20:00", draft.Recommendation);  // due in the evening shift

        var save = new SaveHandoverCommandHandler(t.Db, t.User, t.Clock);
        var h = await save.Handle(new SaveHandoverCommand(a.Id, draft.Situation, draft.Background, draft.Assessment, "Kontrollo temperaturën"), default);
        var again = await save.Handle(new SaveHandoverCommand(a.Id, draft.Situation, null, null, "Kontrollo temperaturën çdo 2 orë"), default);
        Assert.Equal(h.Id, again.Id);   // the author corrects the same handover

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AcknowledgeHandoverCommandHandler(t.Db, t.User, t.Clock).Handle(new AcknowledgeHandoverCommand(h.Id), default));

        var next = new FakeCurrentUser { UserId = 2, UserName = "infermierja@test", HospitalId = 1 };
        t.Clock.UtcNow = t.Clock.UtcNow.AddHours(5);   // 15:00, evening shift
        var ack = await new AcknowledgeHandoverCommandHandler(t.Db, next, t.Clock).Handle(new AcknowledgeHandoverCommand(h.Id), default);
        Assert.Equal("infermierja@test", ack.AcknowledgedByName);

        var board = await new GetShiftBoardQueryHandler(t.Db, t.Facility, next, t.Clock).Handle(new GetShiftBoardQuery(), default);
        Assert.Equal(ShiftKind.Evening, board.Shift);
        Assert.Equal(h.Id, board.Patients.Single().IncomingHandover?.Id);
        Assert.Null(board.Patients.Single().OutgoingHandover);
    }
}
