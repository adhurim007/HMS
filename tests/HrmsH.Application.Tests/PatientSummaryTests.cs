using HrmsH.Application.Patients.Summary;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Domain.Staff;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PatientSummaryTests
{
    [Fact]
    public async Task The_summary_gathers_allergies_diagnoses_therapy_results_vitals_and_what_is_next()
    {
        using var t = new TestDb();
        var now = t.Clock.UtcNow;
        var patient = await t.AddPatientAsync("Agim Gashi");
        patient.DateOfBirth = now.AddYears(-60).AddDays(1);              // birthday tomorrow → still 59
        patient.Allergies = "  penicilinë (shënim i vjetër) ";
        var doctor = new StaffMember { FullName = "Dr. Arben", StaffType = StaffType.Doctor };
        var drug = new Product { Code = "MET", Name = "Metformin 850", DefaultSalePrice = 2 };
        t.Db.AddRange(doctor, drug);
        await t.Db.SaveChangesAsync();

        t.Db.PatientAllergies.AddRange(
            new PatientAllergy { PatientId = patient.Id, Substance = "Ibuprofen", Severity = AllergySeverity.Moderate, RecordedAt = now },
            new PatientAllergy { PatientId = patient.Id, Substance = "Penicilinë", Severity = AllergySeverity.LifeThreatening, RecordedAt = now },
            new PatientAllergy { PatientId = patient.Id, Substance = "Lateks", Severity = AllergySeverity.Mild, RecordedAt = now, IsActive = false });

        // three visits for diabetes (one of them two years ago), one for hypertension
        var visits = new[]
        {
            new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = now.AddDays(-2), DiagnosisCode = "E11", Diagnosis = "Diabeti tip 2" },
            new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = now.AddMonths(-4), DiagnosisCode = "e11 ", Diagnosis = "DM2" },
            new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = now.AddMonths(-6), Diagnosis = "Hipertension arterial" },
            new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = now.AddYears(-2), DiagnosisCode = "E11", Diagnosis = "Diabeti" },
        };
        t.Db.Visits.AddRange(visits);
        await t.Db.SaveChangesAsync();

        var rx = new Prescription { VisitId = visits[0].Id, PatientId = patient.Id, DoctorId = doctor.Id, Status = PrescriptionStatus.Dispensed };
        rx.Items.Add(new PrescriptionItem { ProductId = drug.Id, ProductName = drug.Name, Dosage = "850 mg", Frequency = "2x", Duration = "30 ditë", Quantity = 60 });
        var cancelled = new Prescription { VisitId = visits[1].Id, PatientId = patient.Id, Status = PrescriptionStatus.Cancelled };
        cancelled.Items.Add(new PrescriptionItem { ProductId = drug.Id, ProductName = "Anuluar", Quantity = 1 });
        t.Db.Prescriptions.AddRange(rx, cancelled);

        var admission = new Admission { PatientId = patient.Id, FacilityId = 1, WardId = 1, BedId = 1, AdmittedAt = now.AddDays(-1), AdmittingDiagnosis = "Hiperglicemi" };
        t.Db.Admissions.Add(admission);
        await t.Db.SaveChangesAsync();
        t.Db.MedicationOrders.Add(new MedicationOrder { AdmissionId = admission.Id, DrugName = "Insulinë", Dose = "10 IU", ScheduleTimes = "08:00,20:00", StartAt = now.AddDays(-1) });

        var test = new DiagnosticTest { Code = "GLU", Name = "Glukoza", Price = 2 };
        t.Db.DiagnosticTests.Add(test);
        var order = new LaboratoryOrder { PatientId = patient.Id, ValidatedAt = now.AddHours(-3) };
        var item = new LaboratoryOrderItem { DiagnosticTest = test, Price = 2 };
        order.Items.Add(item);
        var sample = new LaboratorySample { SampleType = "Gjak", SampleBarcode = "S1" };
        order.Samples.Add(sample);
        t.Db.LaboratoryOrders.Add(order);
        await t.Db.SaveChangesAsync();
        item.Results.Add(new LaboratoryResult { LaboratorySampleId = sample.Id, Value = "14.2", Unit = "mmol/L", ReferenceRange = "3.9-6.1", Flag = LaboratoryResultFlag.High, EnteredAt = now.AddHours(-4) });

        t.Db.VitalSigns.AddRange(
            new VitalSigns { PatientId = patient.Id, RecordedAt = now.AddHours(-1), SystolicBp = 150, DiastolicBp = 95, HeartRate = 88 },
            new VitalSigns { PatientId = patient.Id, RecordedAt = now.AddDays(-2), SystolicBp = 140, DiastolicBp = 90, HeartRate = 80 },
            new VitalSigns { PatientId = patient.Id, RecordedAt = now.AddDays(-30), SystolicBp = 120 });
        t.Db.Appointments.AddRange(
            new Appointment { PatientId = patient.Id, DoctorId = doctor.Id, ScheduledStart = now.AddDays(7), Reason = "Kontroll" },
            new Appointment { PatientId = patient.Id, ScheduledStart = now.AddDays(3), Status = AppointmentStatus.Cancelled },
            new Appointment { PatientId = patient.Id, ScheduledStart = now.AddDays(-3) });
        await t.Db.SaveChangesAsync();

        var s = await new GetPatientSummaryQueryHandler(t.Db, t.Clock).Handle(new GetPatientSummaryQuery(patient.Id), default);

        Assert.Equal(59, s.AgeYears);
        Assert.Equal("penicilinë (shënim i vjetër)", s.LegacyAllergies);
        Assert.Equal(new[] { "Penicilinë", "Ibuprofen" }, s.Allergies.Select(a => a.Substance));      // most severe first, ruled-out hidden

        Assert.Equal("Hiperglicemi", s.Diagnoses[0].Text);                                       // most recent first
        var dm = s.Diagnoses.Single(d => d.Code == "E11");
        Assert.Equal(("E11", "Diabeti tip 2", 2), (dm.Code, dm.Text, dm.Times));                       // same code merged, older than a year left out
        Assert.Contains(s.Diagnoses, d => d.Text == "Hipertension arterial" && d.Code == null);
        Assert.Equal("admission", s.Diagnoses[0].Source);

        Assert.Equal(new[] { "Insulinë", "Metformin 850" }, s.Medications.Select(m => m.Medicine));   // ward first, cancelled prescription left out
        Assert.Equal(("ward", "08:00,20:00"), (s.Medications[0].Source, s.Medications[0].Frequency));

        Assert.Equal(4, s.RecentVisits.Count);
        Assert.Equal("Dr. Arben", s.RecentVisits[0].Doctor);
        var glu = Assert.Single(s.RecentResults);
        Assert.Equal(("Glukoza", LaboratoryResultFlag.High, true), (glu.Test, glu.Flag, glu.Validated));
        Assert.Equal((150, 140), (s.LatestVitals!.SystolicBp, s.PreviousVitals!.SystolicBp));
        Assert.Equal("Kontroll", Assert.Single(s.UpcomingAppointments).Reason);
        Assert.Equal("Hiperglicemi", s.ActiveAdmission!.Diagnosis);
        Assert.Equal(0, s.OpenCriticalValues);
    }

    [Fact]
    public async Task An_empty_record_still_gives_a_summary_and_other_hospitals_patients_are_not_found()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var s = await new GetPatientSummaryQueryHandler(t.Db, t.Clock).Handle(new GetPatientSummaryQuery(patient.Id), default);
        Assert.Empty(s.Allergies);
        Assert.Null(s.LatestVitals);
        Assert.Null(s.AgeYears);

        using var other = t.ContextFor(new FakeCurrentUser { HospitalId = 2 });
        await Assert.ThrowsAsync<HrmsH.Application.Common.Exceptions.NotFoundException>(() =>
            new GetPatientSummaryQueryHandler(other, t.Clock).Handle(new GetPatientSummaryQuery(patient.Id), default));
    }
}
