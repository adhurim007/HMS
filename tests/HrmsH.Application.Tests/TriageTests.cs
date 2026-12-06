using HrmsH.Application.Clinical.Triage;
using HrmsH.Application.Queue;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Queue;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class TriageTests
{
    private static TriageLevel Level(TriageObservations o, params TriageSign[] signs) => TriageRules.Suggest(o, signs).Level;

    [Fact]
    public void Observations_and_danger_signs_set_the_most_urgent_level()
    {
        Assert.Equal(TriageLevel.Standard, Level(new TriageObservations()));
        Assert.Equal(TriageLevel.Standard, Level(new(RespiratoryRate: 16, SpO2: 98, Temperature: 36.8m, SystolicBp: 125, HeartRate: 76)));
        Assert.Equal(TriageLevel.Immediate, Level(new(SpO2: 82)));
        Assert.Equal(TriageLevel.Immediate, Level(new(), TriageSign.ActiveSeizure, TriageSign.MinorIllness));
        Assert.Equal(TriageLevel.VeryUrgent, Level(new(PainScore: 9)));
        Assert.Equal(TriageLevel.VeryUrgent, Level(new(), TriageSign.ChestPain));
        Assert.Equal(TriageLevel.Urgent, Level(new(Temperature: 38.9m)));
        Assert.Equal(TriageLevel.Urgent, Level(new(), TriageSign.HeadInjury));
        Assert.Equal(TriageLevel.VeryUrgent, Level(new(Temperature: 38.2m, AgeInMonths: 2)));   // fever in a young infant
        Assert.Equal(TriageLevel.Standard, Level(new(Temperature: 38.2m, AgeInMonths: 40)));
    }

    [Fact]
    public void Blue_only_for_an_administrative_visit_with_nothing_abnormal()
    {
        Assert.Equal(TriageLevel.NonUrgent, Level(new(), TriageSign.AdministrativeOrRepeatPrescription));
        Assert.Equal(TriageLevel.Standard, Level(new(), TriageSign.AdministrativeOrRepeatPrescription, TriageSign.MinorInjury));
        Assert.Equal(TriageLevel.Urgent, Level(new(PainScore: 6), TriageSign.AdministrativeOrRepeatPrescription));
    }

    [Fact]
    public void A_high_news2_raises_the_level_even_when_no_single_value_is_extreme()
    {
        // RR 24 (2), SpO2 94 (1), T 39.2 (2), SBP 105 (1), HR 112 (2) => NEWS2 8
        var s = TriageRules.Suggest(new(RespiratoryRate: 24, SpO2: 94, Temperature: 39.2m, SystolicBp: 105, HeartRate: 112), []);
        Assert.Equal(TriageLevel.VeryUrgent, s.Level);
        Assert.Equal(8, s.News2Score);
        Assert.Equal(TriageLevel.VeryUrgent, s.Findings[0].Level);
    }

    private static TriageInput Input(int? spo2 = null, int? pain = null, decimal? temp = null, params TriageSign[] signs) =>
        new(null, spo2, false, temp, null, null, null, Consciousness.Alert, pain, null, signs);

    private static async Task<QueueTicket> TicketAsync(TestDb t, int number, int minutesAgo)
    {
        var patient = await t.AddPatientAsync("Patient " + number);
        var ticket = new QueueTicket
        {
            PatientId = patient.Id, ServiceDate = t.Clock.UtcNow.Date, Prefix = "A", Number = number,
            CheckedInAt = t.Clock.UtcNow.AddMinutes(-minutesAgo)
        };
        t.Db.QueueTickets.Add(ticket);
        await t.Db.SaveChangesAsync();
        return ticket;
    }

    [Fact]
    public async Task Triage_records_vitals_reorders_the_queue_and_flags_overdue_patients()
    {
        using var t = new TestDb();
        var first = await TicketAsync(t, 1, 90);
        var second = await TicketAsync(t, 2, 30);
        var third = await TicketAsync(t, 3, 20);
        var triage = new TriageQueueTicketCommandHandler(t.Db, t.User, t.Clock);

        var orange = await triage.Handle(new TriageQueueTicketCommand(third.Id, "Dhimbje gjoksi", Input(signs: TriageSign.ChestPain), null, null, null), default);
        Assert.Equal(TriageLevel.VeryUrgent, orange.Level);
        Assert.Null(orange.VitalSignsId);

        var yellow = await triage.Handle(new TriageQueueTicketCommand(first.Id, "Temperaturë", Input(spo2: 97, temp: 38.7m), null, null, null), default);
        Assert.NotNull(yellow.VitalSignsId);
        Assert.Equal(1, await t.Db.VitalSigns.CountAsync());

        var board = await new GetQueueBoardQueryHandler(t.Db, t.Facility, t.Clock).Handle(new GetQueueBoardQuery(null, null), default);
        Assert.Equal([third.Id, first.Id, second.Id], board.Tickets.Select(x => x.Id));
        Assert.True(board.Tickets.Single(x => x.Id == third.Id).IsOverdue);    // orange: 20 min > 10 min target
        Assert.True(board.Tickets.Single(x => x.Id == first.Id).IsOverdue);    // yellow: 90 min > 60 min target
        Assert.False(board.Tickets.Single(x => x.Id == second.Id).IsOverdue);  // not triaged yet
    }

    [Fact]
    public async Task Choosing_a_less_urgent_level_needs_a_reason()
    {
        using var t = new TestDb();
        var ticket = await TicketAsync(t, 1, 5);
        var triage = new TriageQueueTicketCommandHandler(t.Db, t.User, t.Clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() => triage.Handle(
            new TriageQueueTicketCommand(ticket.Id, "Dhimbje", Input(pain: 9), TriageLevel.Standard, null, null), default));

        var saved = await triage.Handle(new TriageQueueTicketCommand(ticket.Id, "Dhimbje", Input(pain: 9), TriageLevel.Standard, "Dhimbje kronike e njohur", null), default);
        Assert.Equal(TriageLevel.VeryUrgent, saved.SuggestedLevel);
        Assert.Equal(TriageLevel.Standard, saved.Level);
        Assert.Equal("Dhimbje kronike e njohur", saved.OverrideReason);

        var upgraded = await triage.Handle(new TriageQueueTicketCommand(ticket.Id, "Dhimbje", Input(pain: 2), TriageLevel.Urgent, null, null), default);
        Assert.Equal(TriageLevel.Urgent, upgraded.Level);                  // more urgent than suggested: allowed without a reason
        Assert.Equal(TriageLevel.Urgent, (await t.Db.QueueTickets.SingleAsync()).TriageLevel);
        Assert.Equal(2, (await new GetPatientTriageQueryHandler(t.Db).Handle(new GetPatientTriageQuery(ticket.PatientId), default)).Count);
    }
}
