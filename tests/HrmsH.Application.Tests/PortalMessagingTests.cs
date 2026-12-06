using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Portal;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Messaging;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using MediatR;
using Xunit;

namespace HrmsH.Application.Tests;

public class PortalMessagingTests
{
    private sealed class PortalMediator : IMediator
    {
        private readonly TestDb _t;
        public PortalMediator(TestDb t) => _t = t;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => request switch
        {
            GetFamilyLinksQuery q => (Task<TResponse>)(object)new GetFamilyLinksQueryHandler(_t.Db).Handle(q, cancellationToken),
            GetPortalAppointmentsQuery => (Task<TResponse>)(object)Task.FromResult<IReadOnlyList<PortalAppointmentDto>>([]),
            GetPortalInvoicesQuery => (Task<TResponse>)(object)Task.FromResult<IReadOnlyList<PortalInvoiceDto>>([]),
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private static void ActAsPatient(FakeCurrentUser u, int patientId)
    {
        u.Roles.Clear(); u.Roles.Add(SystemRoles.Patient); u.PatientId = patientId; u.UserId = 900; u.UserName = "arta@portal";
    }

    private static void ActAsStaff(FakeCurrentUser u, int userId, string role)
    {
        u.Roles.Clear(); u.Roles.Add(role); u.PatientId = null; u.UserId = userId; u.UserName = $"staff{userId}@test";
    }

    [Fact]
    public async Task A_patient_writes_the_clinic_answers_and_the_patient_is_told_once()
    {
        using var t = new TestDb();
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Klinika Dardania" });
        await t.Db.SaveChangesAsync();
        var arta = await t.AddPatientAsync("Arta Krasniqi");
        arta.Email = "arta@example.com";
        var other = await t.AddPatientAsync("Besa Gashi");
        await t.Db.SaveChangesAsync();

        ActAsPatient(t.User, arta.Id);
        var start = new StartPortalThreadCommandHandler(t.Db, t.User, t.Clock);
        var id = await start.Handle(new StartPortalThreadCommand(PortalThreadCategory.Results, " Pyetje për rezultatet ", "A janë normale?", null), default);
        Assert.False(new StartPortalThreadCommandValidator().Validate(new StartPortalThreadCommand(PortalThreadCategory.General, "", "x", null)).IsValid);
        await Assert.ThrowsAsync<NotFoundException>(() => start.Handle(new StartPortalThreadCommand(PortalThreadCategory.General, "S", "B", 12345), default));

        // Another patient cannot read or answer it.
        ActAsPatient(t.User, other.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => new GetMyPortalThreadQueryHandler(t.Db, t.User).Handle(new GetMyPortalThreadQuery(id), default));
        await Assert.ThrowsAsync<NotFoundException>(() => new ReplyPortalThreadCommandHandler(t.Db, t.User, t.Clock).Handle(new ReplyPortalThreadCommand(id, "x"), default));
        Assert.Empty(await new GetMyPortalThreadsQueryHandler(t.Db, t.User).Handle(new GetMyPortalThreadsQuery(), default));

        // Reception sees it as unread; opening marks it read.
        ActAsStaff(t.User, 20, SystemRoles.Reception);
        Assert.Equal(1, await new GetPortalInboxCountQueryHandler(t.Db, t.User).Handle(new GetPortalInboxCountQuery(), default));
        var inbox = await new GetPortalInboxQueryHandler(t.Db, t.User).Handle(new GetPortalInboxQuery(), default);
        Assert.Equal("Pyetje për rezultatet", Assert.Single(inbox).Subject);
        await new GetPortalInboxThreadQueryHandler(t.Db, t.User).Handle(new GetPortalInboxThreadQuery(id), default);
        Assert.Equal(0, await new GetPortalInboxCountQueryHandler(t.Db, t.User).Handle(new GetPortalInboxCountQuery(), default));

        var answer = new AnswerPortalThreadCommandHandler(t.Db, t.User, t.Clock);
        await answer.Handle(new AnswerPortalThreadCommand(id, "Po, janë normale."), default);
        await answer.Handle(new AnswerPortalThreadCommand(id, "Kontrolli pas 6 muajsh.", Close: true), default);
        var mail = Assert.Single(t.Db.OutboundMessages);   // the second answer does not add a second e-mail
        Assert.Equal(nameof(NotificationKind.PortalMessage), mail.Kind);
        Assert.Contains("Pyetje për rezultatet", mail.Body);
        Assert.DoesNotContain("normale", mail.Body);        // the content stays in the portal

        // Pharmacy staff have no inbox.
        ActAsStaff(t.User, 21, SystemRoles.Pharmacist);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetPortalInboxQueryHandler(t.Db, t.User).Handle(new GetPortalInboxQuery(), default));

        // The patient reads the answers; writing again opens the closed conversation.
        ActAsPatient(t.User, arta.Id);
        var notices = await new GetPortalNoticesQueryHandler(t.Db, t.User, t.Clock, new PortalMediator(t)).Handle(new GetPortalNoticesQuery(), default);
        Assert.Equal(PortalNoticeKind.Message, Assert.Single(notices).Kind);
        var detail = await new GetMyPortalThreadQueryHandler(t.Db, t.User).Handle(new GetMyPortalThreadQuery(id), default);
        Assert.Equal(3, detail.Messages.Count);
        Assert.Equal(PortalThreadStatus.Closed, detail.Thread.Status);
        Assert.Null(detail.Thread.MedicalRecordNumber);
        await new ReplyPortalThreadCommandHandler(t.Db, t.User, t.Clock).Handle(new ReplyPortalThreadCommand(id, "Faleminderit"), default);
        Assert.Equal(PortalThreadStatus.Open, t.Db.PortalThreads.Single().Status);

        // At most five open conversations.
        for (var i = 1; i < StartPortalThreadCommandHandler.MaxOpenThreads; i++)
            await start.Handle(new StartPortalThreadCommand(PortalThreadCategory.General, $"S{i}", "B", null), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => start.Handle(new StartPortalThreadCommand(PortalThreadCategory.General, "S6", "B", null), default));
    }

    [Fact]
    public async Task A_doctor_sees_only_conversations_for_them_or_the_clinic()
    {
        using var t = new TestDb();
        var p = await t.AddPatientAsync();
        var me = new StaffMember { FullName = "Dr. Arben", StaffType = StaffType.Doctor, UserId = 50 };
        var colleague = new StaffMember { FullName = "Dr. Blerta", StaffType = StaffType.Doctor, UserId = 51 };
        t.Db.StaffMembers.AddRange(me, colleague);
        await t.Db.SaveChangesAsync();
        t.Db.PortalThreads.AddRange(
            new PortalThread { HospitalId = 1, PatientId = p.Id, Subject = "Mine", DoctorId = me.Id, LastMessageAt = t.Clock.UtcNow, UnreadByStaff = true },
            new PortalThread { HospitalId = 1, PatientId = p.Id, Subject = "General", LastMessageAt = t.Clock.UtcNow, UnreadByStaff = true },
            new PortalThread { HospitalId = 1, PatientId = p.Id, Subject = "Colleague", DoctorId = colleague.Id, LastMessageAt = t.Clock.UtcNow });
        await t.Db.SaveChangesAsync();

        ActAsStaff(t.User, 50, SystemRoles.Doctor);
        var list = await new GetPortalInboxQueryHandler(t.Db, t.User).Handle(new GetPortalInboxQuery(), default);
        Assert.Equal(["General", "Mine"], list.Select(x => x.Subject).OrderBy(x => x));
        Assert.Equal("Dr. Arben", list.Single(x => x.Subject == "Mine").DoctorName);
        var colleagueId = t.Db.PortalThreads.Single(x => x.Subject == "Colleague").Id;
        await Assert.ThrowsAsync<NotFoundException>(() => new GetPortalInboxThreadQueryHandler(t.Db, t.User).Handle(new GetPortalInboxThreadQuery(colleagueId), default));

        ActAsStaff(t.User, 20, SystemRoles.Nurse);
        Assert.Equal(3, (await new GetPortalInboxQueryHandler(t.Db, t.User).Handle(new GetPortalInboxQuery(), default)).Count);
    }

    [Fact]
    public async Task Family_links_are_checked_and_revoking_ends_the_access()
    {
        using var t = new TestDb();
        var mother = await t.AddPatientAsync("Nëna");
        var child = await t.AddPatientAsync("Fëmija");
        child.DateOfBirth = new DateTime(2019, 4, 2);
        await t.Db.SaveChangesAsync();
        var foreign = new Patient { HospitalId = 2, FullName = "Tjetër", MedicalRecordNumber = "FOREIGN01" };
        t.Db.Patients.Add(foreign);
        await t.Db.SaveChangesAsync();

        ActAsStaff(t.User, 20, SystemRoles.Reception);
        var add = new AddFamilyLinkCommandHandler(t.Db, new PortalMediator(t));
        var link = await add.Handle(new AddFamilyLinkCommand(mother.Id, child.MedicalRecordNumber, "nëna"), default);
        Assert.Equal(child.Id, link.DependentPatientId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => add.Handle(new AddFamilyLinkCommand(mother.Id, child.MedicalRecordNumber, "nëna"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => add.Handle(new AddFamilyLinkCommand(mother.Id, mother.MedicalRecordNumber, "vetë"), default));
        await Assert.ThrowsAsync<NotFoundException>(() => add.Handle(new AddFamilyLinkCommand(mother.Id, "FOREIGN01", "x"), default));
        Assert.False(new AddFamilyLinkCommandValidator().Validate(new AddFamilyLinkCommand(mother.Id, "X", "")).IsValid);

        Assert.True(await PortalFamily.MayActForAsync(t.Db, mother.Id, child.Id, default));
        Assert.True(await PortalFamily.MayActForAsync(t.Db, mother.Id, mother.Id, default));
        Assert.False(await PortalFamily.MayActForAsync(t.Db, child.Id, mother.Id, default));   // one direction only
        var family = await new GetPortalFamilyQueryHandler(t.Db).Handle(new GetPortalFamilyQuery(mother.Id), default);
        Assert.Equal([true, false], family.Select(f => f.IsSelf));

        // The link can only be revoked from one of the two records.
        var revoke = new RevokeFamilyLinkCommandHandler(t.Db, t.Clock);
        await Assert.ThrowsAsync<NotFoundException>(() => revoke.Handle(new RevokeFamilyLinkCommand(link.Id, foreign.Id), default));
        await revoke.Handle(new RevokeFamilyLinkCommand(link.Id, child.Id), default);
        Assert.False(await PortalFamily.MayActForAsync(t.Db, mother.Id, child.Id, default));
        Assert.Empty(await new GetFamilyLinksQueryHandler(t.Db).Handle(new GetFamilyLinksQuery(mother.Id), default));
    }
}
