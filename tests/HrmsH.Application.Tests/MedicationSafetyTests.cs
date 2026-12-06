using System.Text.Json;
using HrmsH.Application.Clinical.Allergies;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Application.Pharmacy.Sales.Commands;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class MedicationSafetyTests
{
    [Fact]
    public void Interactions_match_groups_in_both_languages_and_rank_by_severity()
    {
        var found = DrugInteractionRules.Check(
            [(1, "Brufen 400", "ibuprofen"), (2, "Diklofenak 50mg", null)],
            [("Varfarin 5mg", null), ("Sintrom 4", "acenocoumarol"), ("Ibuprofen 600", null)]);

        // ibuprofen + diclofenac (moderate, same order), both NSAIDs + each anticoagulant (major)
        Assert.Equal(InteractionSeverity.Major, found[0].Severity);
        Assert.Contains(found, i => i.MedicineA == "Brufen 400" && i.MedicineB == "Diklofenak 50mg" && i.Severity == InteractionSeverity.Moderate && !i.BIsCurrentTherapy);
        Assert.Contains(found, i => i.MedicineA == "Diklofenak 50mg" && i.MedicineB == "Varfarin 5mg" && i.BIsCurrentTherapy);
        Assert.Equal(4, found.Count(i => i.Severity == InteractionSeverity.Major));
        Assert.Contains(found, i => i.MedicineB == "Ibuprofen 600");              // another NSAID already taken: moderate duplicate

        Assert.Equal(InteractionSeverity.Contraindicated,
            Assert.Single(DrugInteractionRules.Check([(3, "Viagra", "sildenafil")], [("Isosorbid mononitrat", null)])).Severity);
        Assert.Empty(DrugInteractionRules.Check([(4, "Paracetamol", null)], [("Varfarin", null)]));
        Assert.Empty(DrugInteractionRules.Check([(5, "Ibuprofen", null)], [("Ibuprofen", null)]));   // the same medicine is not an interaction
        Assert.False(DrugInteractionRules.NeedsReason(InteractionSeverity.Moderate));
    }

    private sealed class SaleMediator(TestDb t) : IMediator
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default) => request switch
        {
            CreatePharmacySaleCommand c => (Task<TResponse>)(object)new CreatePharmacySaleCommandHandler(t.Db, t.Facility, t.User, t.Clock).Handle(c, ct),
            _ => throw new NotSupportedException(request.GetType().Name)
        };
        public Task Send<TRequest>(TRequest request, CancellationToken ct = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken ct = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken ct = default) where TNotification : INotification => Task.CompletedTask;
    }

    private sealed record Seed(Patient Patient, Visit Visit, Product Warfarin, Product Ibuprofen, Product Paracetamol);

    /// <summary>A patient who already takes warfarin (prescription of an earlier visit) and comes back.</summary>
    private static async Task<Seed> SeedAsync(TestDb t)
    {
        var patient = await t.AddPatientAsync("Shpresa Berisha");
        var doctor = new StaffMember { FullName = "Dr. Own", StaffType = StaffType.Doctor, UserId = 1 };
        var warfarin = new Product { Code = "WAR", Name = "Varfarin 5mg", GenericName = "warfarin", DefaultSalePrice = 2 };
        var ibuprofen = new Product { Code = "IBU", Name = "Brufen 400", GenericName = "ibuprofen", DefaultSalePrice = 3 };
        var paracetamol = new Product { Code = "PAR", Name = "Paracetamol 500", DefaultSalePrice = 1 };
        t.Db.AddRange(doctor, warfarin, ibuprofen, paracetamol);
        await t.Db.SaveChangesAsync();
        foreach (var p in new[] { warfarin, ibuprofen, paracetamol }) await t.AddBatchAsync(p.Id, 100, t.Clock.UtcNow.AddYears(1));

        var earlier = new Visit { PatientId = patient.Id, DoctorId = doctor.Id };
        var today = new Visit { PatientId = patient.Id, DoctorId = doctor.Id };
        t.Db.Visits.AddRange(earlier, today);
        await t.Db.SaveChangesAsync();
        await new UpsertPrescriptionCommandHandler(t.Db, t.User)
            .Handle(new UpsertPrescriptionCommand(earlier.Id, null, [new(warfarin.Id, "5mg", "1x", "30 ditë", 30, null)]), default);
        return new Seed(patient, today, warfarin, ibuprofen, paracetamol);
    }

    [Fact]
    public async Task The_doctor_and_then_the_pharmacist_must_give_a_reason_for_a_major_interaction()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        var upsert = new UpsertPrescriptionCommandHandler(t.Db, t.User);

        var ex = await Assert.ThrowsAsync<AllergyConflictException>(() =>
            upsert.Handle(new UpsertPrescriptionCommand(s.Visit.Id, null, [new(s.Ibuprofen.Id, null, null, null, 10, null)]), default));
        Assert.Empty(ex.Conflicts);
        var hit = Assert.Single(ex.Interactions);
        Assert.True(hit.OtherIsCurrentTherapy && hit.NeedsReason);
        Assert.Contains("Varfarin 5mg", hit.Message);

        var rx = await upsert.Handle(new UpsertPrescriptionCommand(s.Visit.Id, null, [new(s.Ibuprofen.Id, null, null, null, 10, null)], "3 ditë, me INR të kontrolluar"), default);
        Assert.Equal("3 ditë, me INR të kontrolluar", rx.AllergyOverrideReason);

        var dispense = new DispensePrescriptionCommandHandler(t.Db, new SaleMediator(t), t.Facility, t.User, t.Clock);
        await Assert.ThrowsAsync<AllergyConflictException>(() => dispense.Handle(new DispensePrescriptionCommand(rx.Id, []), default));
        Assert.Empty(await t.Db.Invoices.ToListAsync());

        var invoiceId = await dispense.Handle(new DispensePrescriptionCommand(rx.Id, [], "Folëm me mjekun, doza e ulët"), default);
        Assert.True(invoiceId > 0);
        var audit = await t.Db.AuditLogs.SingleAsync(a => a.Action == "MedicationSafetyOverride");
        Assert.Equal((s.Patient.Id, "Prescription", rx.Id), (audit.PatientId!.Value, audit.EntityType, audit.EntityId));
        Assert.StartsWith("Folëm me mjekun", audit.Description);

        // the live check the screens use says the same, and a moderate-only or clean list needs no reason
        var live = await new CheckMedicationSafetyQueryHandler(t.Db, t.Clock).Handle(new CheckMedicationSafetyQuery(s.Patient.Id, [s.Ibuprofen.Id, s.Paracetamol.Id], null), default);
        Assert.True(live.NeedsReason);
        Assert.False((await new CheckMedicationSafetyQueryHandler(t.Db, t.Clock).Handle(new CheckMedicationSafetyQuery(s.Patient.Id, [s.Paracetamol.Id], null), default)).HasFindings);
    }

    [Fact]
    public async Task A_direct_sale_is_checked_too_and_the_flag_cannot_be_sent_by_a_client()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        var sell = new CreatePharmacySaleCommandHandler(t.Db, t.Facility, t.User, t.Clock);

        await Assert.ThrowsAsync<AllergyConflictException>(() => sell.Handle(new CreatePharmacySaleCommand(s.Patient.Id, [new(s.Ibuprofen.Id, 1)]), default));
        Assert.Empty(await t.Db.Invoices.ToListAsync());

        var ok = await sell.Handle(new CreatePharmacySaleCommand(s.Patient.Id, [new(s.Ibuprofen.Id, 1)], "Me recetë të jashtme"), default);
        Assert.Equal(3m, ok.TotalAmount);
        Assert.Equal(("Invoice", ok.Id), await t.Db.AuditLogs.Where(a => a.Action == "MedicationSafetyOverride").Select(a => ValueTuple.Create(a.EntityType, a.EntityId)).SingleAsync());
        Assert.NotNull(await sell.Handle(new CreatePharmacySaleCommand(s.Patient.Id, [new(s.Paracetamol.Id, 1)]), default));   // nothing to warn about

        var fromJson = JsonSerializer.Deserialize<CreatePharmacySaleCommand>(
            """{"patientId":1,"items":[],"safetyChecked":true}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.False(fromJson.SafetyChecked);
    }

    [Fact]
    public async Task Active_ward_orders_count_as_current_therapy_until_stopped()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var clarithro = new Product { Code = "KLA", Name = "Klaritromicin 500", DefaultSalePrice = 5 };
        t.Db.Products.Add(clarithro);
        var admission = new Admission { PatientId = patient.Id, FacilityId = 1, WardId = 1, BedId = 1, AdmittedAt = t.Clock.UtcNow };
        t.Db.Admissions.Add(admission);
        await t.Db.SaveChangesAsync();
        var order = new MedicationOrder { AdmissionId = admission.Id, DrugName = "Simvastatin 40mg", Dose = "40 mg", StartAt = t.Clock.UtcNow };
        t.Db.MedicationOrders.Add(order);
        await t.Db.SaveChangesAsync();
        var check = new CheckMedicationSafetyQueryHandler(t.Db, t.Clock);

        var hit = Assert.Single((await check.Handle(new CheckMedicationSafetyQuery(patient.Id, [clarithro.Id], null), default)).Interactions);
        Assert.Equal(("Simvastatin 40mg", InteractionSeverity.Major), (hit.OtherMedicine, hit.Severity));

        order.Status = MedicationOrderStatus.Stopped;
        await t.Db.SaveChangesAsync();
        Assert.Empty((await check.Handle(new CheckMedicationSafetyQuery(patient.Id, [clarithro.Id], null), default)).Interactions);
    }
}
