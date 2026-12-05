using HrmsH.Application.Clinical.Allergies;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class AllergyTests
{
    private static IReadOnlyList<AllergyConflict> Check(string substance, params (string Name, string? Generic)[] meds) =>
        AllergyRules.Check([(1, substance, AllergySeverity.Severe, null)], meds.Select((m, i) => (i + 1, m.Name, m.Generic)));

    [Theory]
    [InlineData("Penicilinë", "Amoxicillin 500mg", null, AllergyMatchKind.SameClass)]
    [InlineData("penicillin", "Augmentin 1g", "amoxicillin + clavulanic acid", AllergyMatchKind.SameClass)]
    [InlineData("Penicilinë", "Ceftriaxone 1g", null, AllergyMatchKind.CrossReactivity)]
    [InlineData("Aspirinë", "Ibuprofen 400mg", null, AllergyMatchKind.SameClass)]
    [InlineData("Ibuprofen", "Brufen 600mg", "ibuprofen", AllergyMatchKind.SameSubstance)]
    [InlineData("Makrolide", "Azithromycin 500mg", null, AllergyMatchKind.SameClass)]
    [InlineData("Diklofenak", "Diclofenac 75mg/3ml amp.", null, AllergyMatchKind.SameSubstance)]
    [InlineData("Amoksicilin", "Amoxicillin 500mg", null, AllergyMatchKind.SameSubstance)]
    [InlineData("Klaritromicin", "Clarithromycin 500mg", null, AllergyMatchKind.SameSubstance)]
    public void Medicines_are_matched_by_substance_class_and_cross_reactivity(string allergy, string medicine, string? generic, AllergyMatchKind expected) =>
        Assert.Equal(expected, Assert.Single(Check(allergy, (medicine, generic))).Kind);

    [Fact]
    public void Unrelated_medicines_do_not_warn()
    {
        Assert.Empty(Check("Penicilinë", ("Paracetamol 500mg", null), ("Metformin 850mg", null), ("Azithromycin 500mg", null)));
        Assert.Empty(Check("Aspirinë", ("Paracetamol 500mg", null)));
        Assert.Empty(Check("Ar", ("Arnica gel", null)));   // too short to match anything
    }

    private static async Task<(Visit Visit, Product Amox, Product Para)> SeedAsync(TestDb t)
    {
        var patient = await t.AddPatientAsync();
        var visit = new Visit { PatientId = patient.Id };
        var amox = new Product { Code = "AMX", Name = "Amoxicillin 500mg", DefaultSalePrice = 4 };
        var para = new Product { Code = "PAR", Name = "Paracetamol 500mg", DefaultSalePrice = 1 };
        t.Db.AddRange(visit, amox, para);
        await t.Db.SaveChangesAsync();
        await new SavePatientAllergyCommandHandler(t.Db, t.User, t.Clock).Handle(new SavePatientAllergyCommand(
            null, patient.Id, "Penicilinë", AllergyCategory.Medication, AllergySeverity.LifeThreatening, "Anafilaksi", null), default);
        await new SavePatientAllergyCommandHandler(t.Db, t.User, t.Clock).Handle(new SavePatientAllergyCommand(
            null, patient.Id, "Arra", AllergyCategory.Food, AllergySeverity.Severe, null, null), default);
        return (visit, amox, para);
    }

    [Fact]
    public async Task A_conflicting_prescription_needs_a_reason_which_is_kept()
    {
        using var t = new TestDb();
        var (visit, amox, para) = await SeedAsync(t);
        var upsert = new UpsertPrescriptionCommandHandler(t.Db, t.User);

        var ex = await Assert.ThrowsAsync<AllergyConflictException>(() => upsert.Handle(new UpsertPrescriptionCommand(
            visit.Id, null, [new(amox.Id, "1 caps", "3x", "7 ditë", 21, null), new(para.Id, null, null, null, 10, null)]), default));
        var c = Assert.Single(ex.Conflicts);                     // the food allergy is not checked against medicines
        Assert.Equal(amox.Id, c.ProductId);
        Assert.Equal(AllergySeverity.LifeThreatening, c.Severity);
        Assert.Contains("Penicilinë", c.Message);
        Assert.Empty(await t.Db.Prescriptions.ToListAsync());

        var ok = await upsert.Handle(new UpsertPrescriptionCommand(visit.Id, null, [new(amox.Id, null, null, null, 21, null)], "Alergjia u përjashtua me test lëkure"), default);
        Assert.Equal("Alergjia u përjashtua me test lëkure", ok.AllergyOverrideReason);

        var clean = await upsert.Handle(new UpsertPrescriptionCommand(visit.Id, null, [new(para.Id, null, null, null, 10, null)], "not needed"), default);
        Assert.Null(clean.AllergyOverrideReason);                // no conflict → no reason stored
    }

    [Fact]
    public async Task The_same_allergy_cannot_be_entered_twice_and_ruled_out_allergies_stop_warning()
    {
        using var t = new TestDb();
        var (visit, amox, _) = await SeedAsync(t);
        var save = new SavePatientAllergyCommandHandler(t.Db, t.User, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => save.Handle(new SavePatientAllergyCommand(
            null, visit.PatientId, " penicilinë ", AllergyCategory.Medication, AllergySeverity.Mild, null, null), default));

        var allergy = await t.Db.PatientAllergies.FirstAsync(a => a.Substance == "Penicilinë");
        await save.Handle(new SavePatientAllergyCommand(allergy.Id, visit.PatientId, "Penicilinë", AllergyCategory.Medication, AllergySeverity.LifeThreatening, null, "Test negativ", IsActive: false), default);
        Assert.Empty(await new CheckAllergiesQueryHandler(t.Db).Handle(new CheckAllergiesQuery(visit.PatientId, [amox.Id]), default));
    }
}
