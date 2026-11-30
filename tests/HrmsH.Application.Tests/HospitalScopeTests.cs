using HrmsH.Application.Patients.Commands;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class HospitalScopeTests
{
    private static async Task<(int hospitalA, int hospitalB)> SeedTwoHospitalsAsync(TestDb t)
    {
        // Seed as an unscoped (system) context.
        using var system = t.ContextFor(new FakeCurrentUser { UserId = null });
        var a = new Hospital { Name = "A", Code = "A" };
        var b = new Hospital { Name = "B", Code = "B" };
        system.Hospitals.AddRange(a, b);
        await system.SaveChangesAsync();

        var pa = new Patient { HospitalId = a.Id, FullName = "Ana A", MedicalRecordNumber = "100" };
        var pb = new Patient { HospitalId = b.Id, FullName = "Besa B", MedicalRecordNumber = "100" };
        system.Patients.AddRange(pa, pb);
        await system.SaveChangesAsync();

        system.Visits.AddRange(
            new Visit { PatientId = pa.Id, VisitDate = DateTime.UtcNow },
            new Visit { PatientId = pb.Id, VisitDate = DateTime.UtcNow });
        system.Invoices.AddRange(
            new Invoice { InvoiceNumber = "INV-A", PatientId = pa.Id, TotalAmount = 10 },
            new Invoice { InvoiceNumber = "INV-B", PatientId = pb.Id, TotalAmount = 20 });
        await system.SaveChangesAsync();
        return (a.Id, b.Id);
    }

    [Fact]
    public async Task Staff_only_see_patients_visits_and_invoices_of_their_hospital()
    {
        using var t = new TestDb();
        var (a, _) = await SeedTwoHospitalsAsync(t);

        using var db = t.ContextFor(new FakeCurrentUser { UserId = 5, HospitalId = a });

        Assert.Equal(["Ana A"], await db.Patients.Select(p => p.FullName).ToListAsync());
        Assert.Single(await db.Visits.ToListAsync());
        Assert.Equal(["INV-A"], await db.Invoices.Select(i => i.InvoiceNumber).ToListAsync());
    }

    [Fact]
    public async Task Super_admin_sees_every_hospital_and_users_without_hospital_see_nothing()
    {
        using var t = new TestDb();
        await SeedTwoHospitalsAsync(t);

        using var super = t.ContextFor(new FakeCurrentUser { UserId = 1, HospitalId = null, IsSuperAdmin = true });
        Assert.Equal(2, await super.Patients.CountAsync());

        using var orphan = t.ContextFor(new FakeCurrentUser { UserId = 7, HospitalId = null });
        Assert.Equal(0, await orphan.Patients.CountAsync());
        Assert.Equal(0, await orphan.Invoices.CountAsync());
    }

    [Fact]
    public async Task New_patients_get_the_users_hospital_and_mrn_is_unique_per_hospital()
    {
        using var t = new TestDb();
        var (a, b) = await SeedTwoHospitalsAsync(t);

        var userB = new FakeCurrentUser { UserId = 9, HospitalId = b };
        using var dbB = t.ContextFor(userB);
        var handler = new CreatePatientCommandHandler(dbB, userB, new FakeFacilityContext());

        // "100" already exists in both hospitals -> rejected in B.
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(NewPatient("100"), default));

        var created = await handler.Handle(NewPatient("200"), default);
        var saved = await dbB.Patients.SingleAsync(p => p.Id == created.Id);
        Assert.Equal(b, saved.HospitalId);

        // Hospital A cannot see the patient created in B.
        using var dbA = t.ContextFor(new FakeCurrentUser { UserId = 5, HospitalId = a });
        Assert.False(await dbA.Patients.AnyAsync(p => p.Id == created.Id));
    }

    private static CreatePatientCommand NewPatient(string mrn) => new(
        mrn, "New Patient", null, Gender.Unknown, null, null, null, null, null, null,
        null, null, null, null, null, null);
}
