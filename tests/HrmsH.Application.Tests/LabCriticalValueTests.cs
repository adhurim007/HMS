using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Messaging;
using HrmsH.Domain.Staff;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class LabCriticalValueTests
{
    [Fact]
    public void Critical_limits_override_the_flag_and_other_values_follow_the_reference_range()
    {
        Assert.Equal(LaboratoryResultFlag.Critical, LabFlagRules.Resolve("2,4", "3.5-5.1", LaboratoryResultFlag.Normal, 2.5m, 6.5m));
        Assert.Equal(LaboratoryResultFlag.Critical, LabFlagRules.Resolve("6.5", "3.5-5.1", LaboratoryResultFlag.High, 2.5m, 6.5m));
        Assert.Equal(LaboratoryResultFlag.Low, LabFlagRules.Resolve("3.0", "3.5-5.1", LaboratoryResultFlag.Normal, 2.5m, 6.5m));
        Assert.Equal(LaboratoryResultFlag.Normal, LabFlagRules.Resolve("4.2", "3.5-5.1", LaboratoryResultFlag.Normal, null, null));
        Assert.Equal(LaboratoryResultFlag.Critical, LabFlagRules.Resolve("pozitiv", null, LaboratoryResultFlag.Critical, 2.5m, 6.5m));
    }

    private sealed record Seed(int OrderId, int ItemId, int SampleId, StaffMember Doctor, StaffMember Tech);

    private static async Task<Seed> SeedAsync(TestDb t, bool withDoctor = true)
    {
        var patient = await t.AddPatientAsync("Blerim Hoxha");
        var doctor = new StaffMember { FullName = "Dr. Drita", StaffType = StaffType.Doctor, UserId = 7, Email = "drita@spitali.test" };
        var tech = new StaffMember { FullName = "Lab Tech", StaffType = StaffType.Other, UserId = 8 };
        var potassium = new DiagnosticTest { Code = "K", Name = "Kalium", Price = 4m, CriticalLow = 2.5m, CriticalHigh = 6.5m };
        t.Db.AddRange(doctor, tech, potassium);
        await t.Db.SaveChangesAsync();
        var order = await new CreateLaboratoryOrderCommandHandler(t.Db, t.Facility, t.Clock).Handle(new CreateLaboratoryOrderCommand(
            patient.Id, null, withDoctor ? doctor.Id : null, null, LabPriority.High, [new LaboratoryOrderItemInput(potassium.Id, null)]), default);
        var tubes = await new CollectAllSamplesCommandHandler(t.Db, t.Clock).Handle(new CollectAllSamplesCommand(order.Id, tech.Id), default);
        return new Seed(order.Id, order.Items.Single().Id, tubes.Single().Id, doctor, tech);
    }

    private static Task Enter(TestDb t, Seed s, string value) =>
        new EnterLaboratoryResultCommandHandler(t.Db, t.Clock).Handle(
            new EnterLaboratoryResultCommand(s.OrderId, s.ItemId, s.SampleId, value, "mmol/L", "3.5-5.1", LaboratoryResultFlag.Normal, s.Tech.Id), default);

    private static FakeCurrentUser Doctor(int userId = 7) => new() { UserId = userId, UserName = "drita@spitali.test", Roles = { "Doctor" } };
    private static FakeCurrentUser Lab() => new() { UserId = 8, UserName = "lab@spitali.test", Roles = { "Laboratory" } };

    [Fact]
    public async Task A_critical_result_alerts_the_ordering_doctor_and_a_correction_withdraws_it()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);

        await Enter(t, s, "7.1");

        var alert = await t.Db.LabCriticalAlerts.SingleAsync();
        Assert.Equal((s.Doctor.Id, "Kalium", "7.1", t.Clock.UtcNow), (alert.DoctorId!.Value, alert.TestName, alert.Value, alert.RaisedAt));
        Assert.Equal(LaboratoryResultFlag.Critical, (await t.Db.Set<LaboratoryResult>().SingleAsync()).Flag);
        var mail = await t.Db.OutboundMessages.SingleAsync();
        Assert.Equal((MessageChannel.Email, "drita@spitali.test", LabCriticalAlerts.EmailKind), (mail.Channel, mail.Recipient, mail.Kind));
        Assert.DoesNotContain("Blerim", mail.Body);                        // no patient details leave the system

        await Enter(t, s, "7.3");                                           // still critical: same alert, new value, no second e-mail
        Assert.Equal("7.3", (await t.Db.LabCriticalAlerts.SingleAsync()).Value);
        Assert.Equal(1, await t.Db.OutboundMessages.CountAsync());

        await Enter(t, s, "4.8");                                           // typo corrected before anyone acted
        Assert.Empty(await t.Db.LabCriticalAlerts.ToListAsync());
    }

    [Fact]
    public async Task The_doctor_sees_and_confirms_their_alert_and_the_laboratory_is_reminded_to_phone()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t);
        await Enter(t, s, "2.1");
        var id = (await t.Db.LabCriticalAlerts.SingleAsync()).Id;

        var mine = await new GetMyLabCriticalAlertsQueryHandler(t.Db, Doctor(), t.Clock).Handle(new GetMyLabCriticalAlertsQuery(), default);
        Assert.True(Assert.Single(mine).IsMine);
        Assert.Equal("Blerim Hoxha", mine[0].PatientName);
        Assert.Empty(await new GetMyLabCriticalAlertsQueryHandler(t.Db, Lab(), t.Clock).Handle(new GetMyLabCriticalAlertsQuery(), default));
        Assert.Empty(await new GetLabCriticalAlertsQueryHandler(t.Db, Doctor(99), t.Clock).Handle(new GetLabCriticalAlertsQuery(), default));

        t.Clock.UtcNow = t.Clock.UtcNow.AddMinutes(16);                     // nobody confirmed in time
        Assert.True(Assert.Single(await new GetMyLabCriticalAlertsQueryHandler(t.Db, Lab(), t.Clock).Handle(new GetMyLabCriticalAlertsQuery(), default)).NeedsCall);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new AcknowledgeLabCriticalAlertCommandHandler(t.Db, Lab(), t.Clock)
            .Handle(new AcknowledgeLabCriticalAlertCommand(id, CriticalAlertChannel.InApp, null, null), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new AcknowledgeLabCriticalAlertCommandHandler(t.Db, Doctor(99), t.Clock)
            .Handle(new AcknowledgeLabCriticalAlertCommand(id, CriticalAlertChannel.Phone, "Dr. X", null), default));

        var done = await new AcknowledgeLabCriticalAlertCommandHandler(t.Db, Doctor(), t.Clock)
            .Handle(new AcknowledgeLabCriticalAlertCommand(id, CriticalAlertChannel.InApp, null, "  pacienti u thirr  "), default);
        Assert.Equal((CriticalAlertChannel.InApp, "drita@spitali.test", "pacienti u thirr"), (done.Channel!.Value, done.AcknowledgedByName, done.Note));
        Assert.Empty(await new GetMyLabCriticalAlertsQueryHandler(t.Db, Doctor(), t.Clock).Handle(new GetMyLabCriticalAlertsQuery(), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AcknowledgeLabCriticalAlertCommandHandler(t.Db, Doctor(), t.Clock)
            .Handle(new AcknowledgeLabCriticalAlertCommand(id, CriticalAlertChannel.InApp, null, null), default));

        // the history keeps it; the same value entered again does not alarm twice
        var all = await new GetLabCriticalAlertsQueryHandler(t.Db, Lab(), t.Clock).Handle(new GetLabCriticalAlertsQuery(false), default);
        Assert.NotNull(Assert.Single(all).AcknowledgedAt);
        await Enter(t, s, "2.1");
        Assert.Equal(1, await t.Db.LabCriticalAlerts.CountAsync());
    }

    [Fact]
    public async Task Without_a_doctor_the_laboratory_must_phone_and_name_who_was_told()
    {
        using var t = new TestDb();
        var s = await SeedAsync(t, withDoctor: false);
        await Enter(t, s, "6.9");

        var open = Assert.Single(await new GetMyLabCriticalAlertsQueryHandler(t.Db, Lab(), t.Clock).Handle(new GetMyLabCriticalAlertsQuery(), default));
        Assert.True(open.NeedsCall);
        Assert.Empty(await t.Db.OutboundMessages.ToListAsync());

        var validator = new AcknowledgeLabCriticalAlertCommandValidator();
        Assert.False(validator.Validate(new AcknowledgeLabCriticalAlertCommand(open.Id, CriticalAlertChannel.Phone, " ", null)).IsValid);
        var done = await new AcknowledgeLabCriticalAlertCommandHandler(t.Db, Lab(), t.Clock)
            .Handle(new AcknowledgeLabCriticalAlertCommand(open.Id, CriticalAlertChannel.Phone, "Dr. Ilir (urgjenca)", null), default);
        Assert.Equal("Dr. Ilir (urgjenca)", done.CommunicatedTo);
    }
}
