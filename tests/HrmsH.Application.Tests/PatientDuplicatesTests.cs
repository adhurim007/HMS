using HrmsH.Application.Patients.Duplicates;
using HrmsH.Application.Portal;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PatientDuplicatesTests
{
    private sealed class Accounts : IPortalAccountService
    {
        public readonly Dictionary<int, PortalAccountInfo> ByPatient = new();
        public Task<PortalAccountInfo?> FindByPatientAsync(int patientId, CancellationToken ct = default) => Task.FromResult(ByPatient.GetValueOrDefault(patientId));
        public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> CreateAsync(string email, string password, int patientId, int? hospitalId, CancellationToken ct = default) => Task.FromResult(0);
        public Task DisableAsync(int patientId, CancellationToken ct = default) => Task.CompletedTask;
        public Task RelinkAsync(int fromPatientId, int toPatientId, CancellationToken ct = default)
        {
            if (ByPatient.Remove(fromPatientId, out var a)) ByPatient[toPatientId] = a;
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData("Arbën Krasniqi", "KRASNIQI  arben", true)]
    [InlineData("Çlirim Gashi", "Clirim Gashi", true)]
    [InlineData("Arben Krasniqi", "Arben Krasniqi Berisha", false)]
    [InlineData("Arben", "Arben", false)]   // a single name is too little to compare
    public void Names_match_ignoring_order_case_and_diacritics(string a, string b, bool same) =>
        Assert.Equal(same, PatientMatching.NameKey(a) is { } k && k == PatientMatching.NameKey(b));

    [Fact]
    public void Phones_match_with_or_without_country_code()
    {
        Assert.Equal(PatientMatching.PhoneKey("+383 44 123 456"), PatientMatching.PhoneKey("044-123-456"));
        Assert.Equal(PatientMatching.PhoneKey("00383 44123456"), PatientMatching.PhoneKey("44123456"));
        Assert.Null(PatientMatching.PhoneKey("12345"));
    }

    [Fact]
    public void Same_name_with_different_birth_dates_is_not_a_duplicate()
    {
        var a = PatientMatching.Candidate.From(1, "Arben Krasniqi", "044123456", null, new DateTime(1990, 1, 1));
        var b = PatientMatching.Candidate.From(2, "Arben Krasniqi", "044123456", null, new DateTime(2015, 6, 1));   // father and son share a phone
        var c = PatientMatching.Candidate.From(3, "Krasniqi Arbën", null, null, new DateTime(1990, 1, 1));
        Assert.Null(PatientMatching.Compare(a, b));
        Assert.Equal(DuplicateReason.NameAndBirthDate, PatientMatching.Compare(a, c));
        Assert.Equal(DuplicateReason.PhoneAndBirthDate, PatientMatching.Compare(a,
            PatientMatching.Candidate.From(4, "Arben K.", "+38344123456", null, new DateTime(1990, 1, 1))));
    }

    private static async Task<Patient> AddAsync(TestDb t, string name, DateTime? dob = null, string? phone = null, string? email = null)
    {
        var p = new Patient { HospitalId = t.User.HospitalId, FullName = name, DateOfBirth = dob, Phone = phone, Email = email, MedicalRecordNumber = "MRN-" + Guid.NewGuid().ToString("N")[..6] };
        t.Db.Patients.Add(p);
        await t.Db.SaveChangesAsync();
        return p;
    }

    [Fact]
    public async Task Duplicates_are_listed_until_dismissed_and_the_registration_check_warns()
    {
        using var t = new TestDb();
        var a = await AddAsync(t, "Arbën Krasniqi", new DateTime(1990, 1, 1), "044123456");
        var b = await AddAsync(t, "Krasniqi Arben", new DateTime(1990, 1, 1));
        await AddAsync(t, "Arben Krasniqi", new DateTime(2015, 6, 1), "044123456");
        await AddAsync(t, "Drita Berisha", new DateTime(1985, 3, 3));

        var list = await new GetDuplicatePatientsQueryHandler(t.Db).Handle(new GetDuplicatePatientsQuery(), default);
        var pair = Assert.Single(list);
        Assert.Equal((a.Id, b.Id), (pair.A.Id, pair.B.Id));
        Assert.Equal(DuplicateConfidence.High, pair.Confidence);

        var check = await new CheckPossibleDuplicatesQueryHandler(t.Db).Handle(
            new CheckPossibleDuplicatesQuery("arben krasniqi", new DateTime(1990, 1, 1), null, null), default);
        Assert.Equal(2, check.Count);
        Assert.Empty(await new CheckPossibleDuplicatesQueryHandler(t.Db).Handle(
            new CheckPossibleDuplicatesQuery("Besnik Hoxha", new DateTime(1990, 1, 1), null, null), default));

        await new DismissDuplicateCommandHandler(t.Db, t.User).Handle(new DismissDuplicateCommand(b.Id, a.Id), default);
        Assert.Empty(await new GetDuplicatePatientsQueryHandler(t.Db).Handle(new GetDuplicatePatientsQuery(), default));
    }

    [Fact]
    public async Task Merging_moves_history_fills_gaps_and_relinks_the_portal_account()
    {
        using var t = new TestDb();
        var keep = await AddAsync(t, "Arbën Krasniqi", new DateTime(1990, 1, 1));
        var merge = await AddAsync(t, "Arben Krasniqi", new DateTime(1990, 1, 1), "044123456", "arben@example.com");
        merge.ChronicConditions = "Diabet tip 2";
        t.Db.Visits.Add(new Visit { PatientId = merge.Id });
        t.Db.Appointments.Add(new Appointment { PatientId = merge.Id, ScheduledStart = t.Clock.UtcNow });
        t.Db.PatientAllergies.AddRange(
            new PatientAllergy { PatientId = keep.Id, Substance = "Penicilinë", Severity = AllergySeverity.Moderate },
            new PatientAllergy { PatientId = merge.Id, Substance = "penicilline", Severity = AllergySeverity.LifeThreatening, Reaction = "Anafilaksi" },
            new PatientAllergy { PatientId = merge.Id, Substance = "Arra", Category = AllergyCategory.Food });
        await t.Db.SaveChangesAsync();
        await t.AddInvoiceAsync(merge.Id, 20);
        var accounts = new Accounts();
        accounts.ByPatient[merge.Id] = new PortalAccountInfo(7, "arben@example.com", false);

        var result = await new MergePatientsCommandHandler(t.Db, t.User, accounts, t.Clock).Handle(new MergePatientsCommand(keep.Id, merge.Id), default);

        Assert.Equal(keep.Id, result.KeptPatientId);
        Assert.Equal(1, await t.Db.Visits.CountAsync(v => v.PatientId == keep.Id));
        Assert.Equal(1, await t.Db.Appointments.CountAsync(a => a.PatientId == keep.Id));
        Assert.Equal(1, await t.Db.Invoices.CountAsync(i => i.PatientId == keep.Id));
        Assert.False(await t.Db.Patients.AnyAsync(p => p.Id == merge.Id));

        var allergies = await t.Db.PatientAllergies.Where(a => a.PatientId == keep.Id).OrderBy(a => a.Substance).ToListAsync();
        Assert.Equal(["Arra", "Penicilinë"], allergies.Select(a => a.Substance));
        Assert.Equal(AllergySeverity.LifeThreatening, allergies[1].Severity);

        var kept = await t.Db.Patients.SingleAsync(p => p.Id == keep.Id);
        Assert.Equal("044123456", kept.Phone);
        Assert.Equal("Diabet tip 2", kept.ChronicConditions);
        Assert.True(accounts.ByPatient.ContainsKey(keep.Id));
        Assert.Contains(await t.Db.AuditLogs.ToListAsync(), l => l.Action == "Merged" && l.EntityId == keep.Id);
    }

    [Fact]
    public async Task Two_portal_accounts_block_the_merge()
    {
        using var t = new TestDb();
        var a = await AddAsync(t, "Arben Krasniqi");
        var b = await AddAsync(t, "Arben Krasniqi");
        var accounts = new Accounts();
        accounts.ByPatient[a.Id] = new PortalAccountInfo(1, "a@x.com", false);
        accounts.ByPatient[b.Id] = new PortalAccountInfo(2, "b@x.com", false);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MergePatientsCommandHandler(t.Db, t.User, accounts, t.Clock).Handle(new MergePatientsCommand(a.Id, b.Id), default));
        Assert.Equal(2, await t.Db.Patients.CountAsync());
    }
}
