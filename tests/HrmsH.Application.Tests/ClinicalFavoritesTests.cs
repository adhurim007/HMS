using HrmsH.Application.Clinical.Favorites;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Domain.Staff;
using Xunit;

namespace HrmsH.Application.Tests;

public class ClinicalFavoritesTests
{
    private static async Task<(StaffMember Doctor, Product Metformin, Product Ibuprofen)> SeedAsync(TestDb t)
    {
        t.User.UserId = 50;
        t.User.Roles.Add(SystemRoles.Doctor);
        var doctor = new StaffMember { FullName = "Dr. Arben", StaffType = StaffType.Doctor, DepartmentId = 3, UserId = 50 };
        var metformin = new Product { Code = "MET", Name = "Metformin 850mg", DefaultSalePrice = 2 };
        var ibuprofen = new Product { Code = "IBU", Name = "Ibuprofen 400mg", DefaultSalePrice = 1 };
        t.Db.AddRange(doctor, metformin, ibuprofen);
        t.Db.Icd10Codes.AddRange(
            new Icd10Code { Code = "E11", Title = "Type 2 diabetes mellitus", LocalTitle = "Diabeti tip 2" },
            new Icd10Code { Code = "J20.9", Title = "Acute bronchitis, unspecified" },
            new Icd10Code { Code = "I10", Title = "Essential hypertension" });
        await t.Db.SaveChangesAsync();

        var patient = await t.AddPatientAsync();
        var now = t.Clock.UtcNow;
        string?[] codes = ["E11", "E11", "E11", "J20.9", null];
        foreach (var c in codes)
            t.Db.Visits.Add(new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = now.AddDays(-3), DiagnosisCode = c });
        // An old visit and another doctor's visit do not count.
        t.Db.Visits.Add(new Visit { PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = now.AddDays(-400), DiagnosisCode = "I10" });
        t.Db.Visits.Add(new Visit { PatientId = patient.Id, DoctorId = doctor.Id + 100, VisitDate = now, DiagnosisCode = "I10" });
        await t.Db.SaveChangesAsync();

        var visitId = t.Db.Visits.First().Id;
        for (var i = 0; i < 3; i++)
        {
            var rx = new Prescription { VisitId = visitId, PatientId = patient.Id, DoctorId = doctor.Id };
            rx.Items.Add(new PrescriptionItem { ProductId = metformin.Id, ProductName = metformin.Name, Dosage = "850 mg", Frequency = i < 2 ? "2x" : "1x", Duration = "30 ditë", Quantity = 60 });
            t.Db.Prescriptions.Add(rx);
        }
        await t.Db.SaveChangesAsync();
        return (doctor, metformin, ibuprofen);
    }

    private static GetMyFavoritesQueryHandler Favorites(TestDb t) =>
        new(t.Db, t.User, new CurrentClinician(t.User, t.Db), t.Clock);

    [Fact]
    public async Task Suggestions_come_from_the_doctors_own_recent_work_with_the_usual_dosing()
    {
        using var t = new TestDb();
        var (_, metformin, _) = await SeedAsync(t);

        var mine = await Favorites(t).Handle(new GetMyFavoritesQuery(), default);

        Assert.Equal(["E11", "J20.9"], mine.Diagnoses.Select(d => d.Code));
        Assert.Equal("Diabeti tip 2", mine.Diagnoses[0].Label);
        Assert.Equal(3, mine.Diagnoses[0].Uses);
        Assert.All(mine.Diagnoses, d => Assert.False(d.Pinned));

        var med = Assert.Single(mine.Medicines);
        Assert.Equal(metformin.Id, med.ProductId);
        Assert.Equal("2x", med.Frequency);   // written twice out of three
        Assert.Equal(60, med.Quantity);
    }

    [Fact]
    public async Task Pinning_moves_an_item_out_of_suggestions_and_pinning_again_updates_it()
    {
        using var t = new TestDb();
        var (_, metformin, ibuprofen) = await SeedAsync(t);
        var pin = new PinFavoriteCommandHandler(t.Db, t.User);

        await pin.Handle(new PinFavoriteCommand(FavoriteKind.Diagnosis, "e11", null), default);
        await pin.Handle(new PinFavoriteCommand(FavoriteKind.Medicine, null, ibuprofen.Id, "400 mg", "3x", "5 ditë", 15), default);
        await pin.Handle(new PinFavoriteCommand(FavoriteKind.Medicine, null, ibuprofen.Id, "400 mg", "2x", "5 ditë", 10), default);

        var mine = await Favorites(t).Handle(new GetMyFavoritesQuery(), default);
        Assert.Equal(["E11", "J20.9"], mine.Diagnoses.Select(d => d.Code));
        Assert.True(mine.Diagnoses[0].Pinned);
        Assert.Equal(3, mine.Diagnoses[0].Uses);

        Assert.Equal([ibuprofen.Id, metformin.Id], mine.Medicines.Select(m => m.ProductId!.Value));
        var ibu = mine.Medicines[0];
        Assert.True(ibu.Pinned);
        Assert.Equal("2x", ibu.Frequency);
        Assert.Equal(1, t.Db.ClinicalFavorites.Count(f => f.Kind == FavoriteKind.Medicine));

        await Assert.ThrowsAsync<NotFoundException>(() => pin.Handle(new PinFavoriteCommand(FavoriteKind.Diagnosis, "ZZ99", null), default));
    }

    [Fact]
    public async Task Favourites_are_private()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        var fav = await new PinFavoriteCommandHandler(t.Db, t.User).Handle(new PinFavoriteCommand(FavoriteKind.Diagnosis, "I10", null), default);

        var other = new FakeCurrentUser { UserId = 77, HospitalId = 1 };
        other.Roles.Add(SystemRoles.Doctor);
        await Assert.ThrowsAsync<NotFoundException>(() => new UnpinFavoriteCommandHandler(t.Db, other).Handle(new UnpinFavoriteCommand(fav.Id!.Value), default));

        var othersView = await new GetMyFavoritesQueryHandler(t.Db, other, new CurrentClinician(other, t.Db), t.Clock).Handle(new GetMyFavoritesQuery(), default);
        Assert.Empty(othersView.Diagnoses);

        await new UnpinFavoriteCommandHandler(t.Db, t.User).Handle(new UnpinFavoriteCommand(fav.Id!.Value), default);
        Assert.DoesNotContain(t.Db.ClinicalFavorites, f => f.Id == fav.Id);
    }

    [Fact]
    public async Task Templates_are_personal_or_shared_and_only_administrators_manage_shared_ones()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        var upsert = new UpsertClinicalTemplateCommandHandler(t.Db, t.User);

        var own = await upsert.Handle(new UpsertClinicalTemplateCommand(null, "Kontroll diabeti", false, null, "Kontroll", "Glicemia...", "Diabeti tip 2", "e11"), default);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            upsert.Handle(new UpsertClinicalTemplateCommand(null, "Për të gjithë", true, null, "Dhimbje koke", null, null, null), default));

        var admin = new FakeCurrentUser { UserId = 1, HospitalId = 1 };
        admin.Roles.Add(SystemRoles.HospitalAdmin);
        var adminUpsert = new UpsertClinicalTemplateCommandHandler(t.Db, admin);
        var shared = await adminUpsert.Handle(new UpsertClinicalTemplateCommand(null, "Bronkit", true, null, "Kollë", null, "Bronkit akut", "J20.9"), default);
        await Assert.ThrowsAsync<NotFoundException>(() =>   // department 9 does not exist
            adminUpsert.Handle(new UpsertClinicalTemplateCommand(null, "Vetëm kardiologji", true, 9, "Dhimbje gjoksi", null, null, null), default));
        Assert.DoesNotContain(t.Db.ClinicalTemplates, x => x.Name == "Vetëm kardiologji");

        var picker = await new GetClinicalTemplatesQueryHandler(t.Db, t.User, new CurrentClinician(t.User, t.Db)).Handle(new GetClinicalTemplatesQuery(), default);
        Assert.Equal([own, shared], picker.Select(p => p.Id));
        Assert.True(picker[0].CanEdit);
        Assert.False(picker[1].CanEdit);
        Assert.Equal("E11", picker[0].DiagnosisCode);

        // The doctor cannot change or delete the shared template, and does not see another doctor's own ones.
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            upsert.Handle(new UpsertClinicalTemplateCommand(shared, "Bronkit 2", false, null, "Kollë", null, null, null), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            new DeleteClinicalTemplateCommandHandler(t.Db, t.User).Handle(new DeleteClinicalTemplateCommand(shared), default));
        var adminView = await new GetClinicalTemplatesQueryHandler(t.Db, admin, new CurrentClinician(admin, t.Db)).Handle(new GetClinicalTemplatesQuery(false), default);
        Assert.DoesNotContain(adminView, x => x.Id == own);
    }

    [Fact]
    public void A_template_needs_some_content()
    {
        var v = new UpsertClinicalTemplateCommandValidator();
        Assert.False(v.Validate(new UpsertClinicalTemplateCommand(null, "Bosh", false, null, null, " ", null, null)).IsValid);
        Assert.False(v.Validate(new UpsertClinicalTemplateCommand(null, "Dept", false, 3, "x", null, null, null)).IsValid);
        Assert.True(v.Validate(new UpsertClinicalTemplateCommand(null, "Ok", true, 3, "x", null, null, null)).IsValid);
    }
}
