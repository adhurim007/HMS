using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Clinical.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Staff;
using HrmsH.Infrastructure.Documents;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class ClinicalDocumentsTests
{
    private sealed class Links : IPublicLinks
    {
        public string Verification(string code) => $"https://demo.example/verify/{code}";
    }

    private static async Task<(int PatientId, StaffMember Doctor, StaffMember Other)> SeedAsync(TestDb t)
    {
        var patient = await t.AddPatientAsync("Arta Krasniqi");
        var doctor = new StaffMember { FullName = "Dr. Own", StaffType = StaffType.Doctor, UserId = 10, IsActive = true };
        var other = new StaffMember { FullName = "Dr. Other", StaffType = StaffType.Doctor, UserId = 20, IsActive = true };
        t.Db.StaffMembers.AddRange(doctor, other);
        t.Db.Icd10Codes.Add(new Icd10Code { Code = "J20.9", Title = "Acute bronchitis, unspecified" });
        await t.Db.SaveChangesAsync();
        t.User.UserId = 10;
        t.User.Roles.Add("Doctor");
        return (patient.Id, doctor, other);
    }

    private static CurrentClinician Clinician(TestDb t) => new(t.User, t.Db);

    private static IssueMedicalCertificateCommand SickLeave(int patientId, int days = 3, bool show = false) =>
        new(patientId, null, MedicalCertificateType.SickLeave, new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30).AddDays(days - 1), "j20.9", null, show, "Pushim dhe lëngje");

    [Fact]
    public async Task A_doctor_issues_a_numbered_verifiable_sick_leave()
    {
        using var t = new TestDb();
        var (pid, doctor, _) = await SeedAsync(t);

        var c = await new IssueMedicalCertificateCommandHandler(t.Db, Clinician(t), t.Clock).Handle(SickLeave(pid, 5), default);
        Assert.Equal("RM-2026-" + c.Id.ToString("D5"), c.Number);
        Assert.Matches("^[A-Z2-9]{5}-[A-Z2-9]{5}$", c.VerificationCode);
        Assert.Equal(5, c.Days);
        Assert.Equal("J20.9", c.DiagnosisCode);
        Assert.Equal("Acute bronchitis, unspecified", c.Diagnosis);   // title filled from ICD-10
        Assert.Equal(doctor.Id, c.DoctorId);

        var verify = new VerifyClinicalDocumentQueryHandler(t.Db, t.Clock);
        var v = await verify.Handle(new VerifyClinicalDocumentQuery(c.VerificationCode.ToLowerInvariant().Replace("-", "")), default);
        Assert.True(v.IsValid);
        Assert.Equal("A.K.", v.PatientInitials);
        Assert.Equal("Dr. Own", v.DoctorName);

        await new CancelMedicalCertificateCommandHandler(t.Db, Clinician(t)).Handle(new CancelMedicalCertificateCommand(c.Id, "Gabim në data"), default);
        Assert.False((await verify.Handle(new VerifyClinicalDocumentQuery(c.VerificationCode), default)).IsValid);
        await Assert.ThrowsAsync<NotFoundException>(() => verify.Handle(new VerifyClinicalDocumentQuery("AAAAA-BBBBB"), default));
    }

    [Fact]
    public async Task Certificates_follow_the_rules()
    {
        using var t = new TestDb();
        var (pid, _, _) = await SeedAsync(t);
        var validator = new IssueMedicalCertificateCommandValidator();
        Assert.False(validator.Validate(SickLeave(pid, 31)).IsValid);                                     // longer than 30 days
        Assert.False(validator.Validate(SickLeave(pid) with { ValidTo = null }).IsValid);                 // sick leave needs an end
        Assert.False(validator.Validate(SickLeave(pid) with { ValidTo = new DateOnly(2026, 11, 29) }).IsValid);   // ends before it starts

        var issue = new IssueMedicalCertificateCommandHandler(t.Db, Clinician(t), t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>                                         // backdated more than 3 days
            issue.Handle(SickLeave(pid) with { ValidFrom = new DateOnly(2026, 11, 20), ValidTo = new DateOnly(2026, 11, 22) }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>                                         // print diagnosis without one
            issue.Handle(SickLeave(pid, show: true) with { DiagnosisCode = null }, default));

        t.User.Roles.Clear();
        t.User.Roles.Add("Reception");
        t.User.UserId = 99;                                                                                // no doctor staff record
        var asReception = new IssueMedicalCertificateCommandHandler(t.Db, Clinician(t), t.Clock);          // a new request: fresh clinician
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => asReception.Handle(SickLeave(pid), default));
    }

    [Fact]
    public async Task Referrals_are_followed_until_closed_and_only_by_their_doctor()
    {
        using var t = new TestDb();
        var (pid, _, other) = await SeedAsync(t);
        var r = await new IssueReferralCommandHandler(t.Db, Clinician(t), t.Clock).Handle(new IssueReferralCommand(
            pid, null, "Kardiologji", "QKUK", null, ReferralUrgency.Urgent, "Dhimbje në gjoks gjatë mundimit", "EKG pa ndryshime", "J20.9", null), default);
        Assert.StartsWith("REF-2026-", r.Number);
        Assert.Equal(ReferralStatus.Issued, r.Status);

        var update = new UpdateReferralStatusCommandHandler(t.Db, Clinician(t), t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => update.Handle(new UpdateReferralStatusCommand(r.Id, ReferralStatus.Cancelled, null), default));
        var scheduled = await update.Handle(new UpdateReferralStatusCommand(r.Id, ReferralStatus.Scheduled, "15.12. ora 10:00"), default);
        Assert.Equal("15.12. ora 10:00", scheduled.StatusNote);
        await update.Handle(new UpdateReferralStatusCommand(r.Id, ReferralStatus.Completed, "Angina stabile, terapi e re"), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => update.Handle(new UpdateReferralStatusCommand(r.Id, ReferralStatus.Scheduled, null), default));

        t.User.UserId = 20;   // another doctor-only user
        var second = await new IssueReferralCommandHandler(t.Db, new CurrentClinician(new FakeCurrentUser { UserId = 10, Roles = { "Doctor" } }, t.Db), t.Clock)
            .Handle(new IssueReferralCommand(pid, null, "Neurologji", null, null, ReferralUrgency.Routine, "Kokëdhimbje", null, null, null), default);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            new UpdateReferralStatusCommandHandler(t.Db, Clinician(t), t.Clock).Handle(new UpdateReferralStatusCommand(second.Id, ReferralStatus.Scheduled, null), default));
        Assert.Equal(2, (await new GetPatientClinicalDocumentsQueryHandler(t.Db).Handle(new GetPatientClinicalDocumentsQuery(pid), default)).Referrals.Count);
        Assert.NotEqual(0, other.Id);
    }

    [Fact]
    public async Task Both_documents_render_as_pdf()
    {
        using var t = new TestDb();
        var (pid, _, _) = await SeedAsync(t);
        var c = await new IssueMedicalCertificateCommandHandler(t.Db, Clinician(t), t.Clock).Handle(SickLeave(pid, 3, show: true), default);
        var r = await new IssueReferralCommandHandler(t.Db, Clinician(t), t.Clock).Handle(new IssueReferralCommand(
            pid, null, "Kardiologji", null, null, ReferralUrgency.Emergency, "Dhimbje në gjoks", null, null, null), default);
        var handler = new GetClinicalDocumentPdfQueryHandler(t.Db, new QuestPdfClinicalDocumentRenderer(), t.User, t.Clock, new Links());

        foreach (var (kind, id) in new[] { (ClinicalDocumentKind.Certificate, c.Id), (ClinicalDocumentKind.Referral, r.Id) })
        {
            var pdf = await handler.Handle(new GetClinicalDocumentPdfQuery(kind, id), default);
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Content, 0, 4));
        }
        Assert.Equal(c.Number + ".pdf", (await handler.Handle(new GetClinicalDocumentPdfQuery(ClinicalDocumentKind.Certificate, c.Id), default)).FileName);
    }
}
