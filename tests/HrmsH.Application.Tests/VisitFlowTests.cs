using HrmsH.Application.Appointments;
using HrmsH.Application.Appointments.Commands;
using HrmsH.Application.Appointments.Queries;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Common.Security;
using HrmsH.Application.Patients.Visits;
using HrmsH.Application.Patients.Visits.Commands;
using HrmsH.Application.Queue;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Messaging;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Queue;
using HrmsH.Domain.Staff;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class VisitFlowTests
{
    // FakeClock: Monday 2026-11-30 10:00, local = UTC.
    private static async Task<(StaffMember Doctor, Patient Patient)> SeedAsync(TestDb t)
    {
        var d = new StaffMember { FullName = "Dr. Arben", StaffType = StaffType.Doctor, UserId = 1, DepartmentId = 1 };
        t.Db.StaffMembers.Add(d);
        var p = await t.AddPatientAsync("Drita Gashi");
        t.User.Roles.Add("Doctor");
        return (d, p);
    }

    private static CurrentClinician Clinician(TestDb t) => new(t.User, t.Db);
    private static StartVisitCommandHandler Start(TestDb t) => new(t.Db, Clinician(t), t.Facility, t.Clock);
    private static CreateAppointmentCommandHandler Book(TestDb t) => new(t.Db, t.Facility, Clinician(t), t.Clock);

    private static async Task<Appointment> AppointmentAsync(TestDb t, int doctorId, int patientId, DateTime start)
    {
        var a = new Appointment { DoctorId = doctorId, PatientId = patientId, ScheduledStart = start, ScheduledEnd = start.AddMinutes(30) };
        t.Db.Appointments.Add(a);
        await t.Db.SaveChangesAsync();
        return a;
    }

    [Fact]
    public async Task Editing_a_visit_keeps_billed_services_and_updates_the_rest()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        var item = new ServiceItem { Code = "K", Name = "Konsultë", Price = 20 };
        t.Db.ServiceItems.Add(item);
        var visit = new Visit { PatientId = p.Id, DoctorId = d.Id };
        t.Db.Visits.Add(visit);
        await t.Db.SaveChangesAsync();
        var billed = new VisitService { VisitId = visit.Id, ServiceItemId = item.Id, UnitPrice = 20, IsBilled = true };
        var open = new VisitService { VisitId = visit.Id, ServiceItemId = item.Id, UnitPrice = 20 };
        t.Db.VisitServices.AddRange(billed, open);
        await t.Db.SaveChangesAsync();
        var update = new UpdateVisitCommandHandler(t.Db, t.Facility, Clinician(t));

        // The billed line is left out and the open one sent back changed, plus a new one without a price.
        await update.Handle(new UpdateVisitCommand(visit.Id, null, d.Id, null, null, "n", null, null,
            [new VisitServiceInput(item.Id, 3, 15, null, open.Id), new VisitServiceInput(item.Id, 1, null, null)]), default);
        var lines = await t.Db.VisitServices.Where(s => s.VisitId == visit.Id).OrderBy(s => s.Id).ToListAsync();
        Assert.Equal(3, lines.Count);
        Assert.True(lines[0].Id == billed.Id && lines[0].IsBilled);
        Assert.Equal((3, 15m), (lines[1].Quantity, lines[1].UnitPrice));
        Assert.Equal(20m, lines[2].UnitPrice);          // catalogue price

        // No list: untouched. Empty list: only the billed line stays.
        await update.Handle(new UpdateVisitCommand(visit.Id, null, d.Id, null, null, "n", null, null, null), default);
        Assert.Equal(3, await t.Db.VisitServices.CountAsync(s => s.VisitId == visit.Id));
        await update.Handle(new UpdateVisitCommand(visit.Id, null, d.Id, null, null, "n", null, null, []), default);
        Assert.Equal(billed.Id, (await t.Db.VisitServices.SingleAsync(s => s.VisitId == visit.Id)).Id);
    }

    [Fact]
    public async Task Check_in_start_and_finish_carry_the_appointment_and_ticket_along()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        var a = await AppointmentAsync(t, d.Id, p.Id, t.Clock.UtcNow.AddHours(1));
        var item = new ServiceItem { Code = "K", Name = "Kontroll", Price = 12 };
        t.Db.ServiceItems.Add(item);
        await t.Db.SaveChangesAsync();
        a.ServiceItemId = item.Id;
        await t.Db.SaveChangesAsync();

        var ticket = await new CheckInPatientCommandHandler(t.Db, t.Facility, t.Clock).Handle(new CheckInPatientCommand(p.Id, null, null, a.Id, QueuePriority.Normal, null), default);
        var myDay = new GetMyDayQueryHandler(t.Db, Clinician(t), t.Facility, t.Clock);
        var row = Assert.Single((await myDay.Handle(new GetMyDayQuery(), default)).Rows);
        Assert.Equal(MyDayState.Waiting, row.State);

        var visit = await Start(t).Handle(new StartVisitCommand(a.Id, null, null), default);
        Assert.Equal(visit.Id, (await Start(t).Handle(new StartVisitCommand(null, ticket.Id, null), default)).Id);   // same visit
        Assert.Equal(12m, Assert.Single(visit.Services).UnitPrice);
        Assert.Equal(QueueTicketStatus.InService, (await t.Db.QueueTickets.SingleAsync()).Status);
        Assert.Equal(MyDayState.InVisit, Assert.Single((await myDay.Handle(new GetMyDayQuery(), default)).Rows).State);

        var complete = new CompleteVisitCommandHandler(t.Db, Clinician(t), t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => complete.Handle(new CompleteVisitCommand(visit.Id), default));  // nothing written
        var update = new UpdateVisitCommandHandler(t.Db, t.Facility, Clinician(t));
        var write = new UpdateVisitCommand(visit.Id, null, d.Id, null, null, null, "Grip", null, null);
        await update.Handle(write, default);
        await complete.Handle(new CompleteVisitCommand(visit.Id), default);

        Assert.Equal(AppointmentStatus.Completed, (await t.Db.Appointments.SingleAsync()).Status);
        Assert.Equal(QueueTicketStatus.Completed, (await t.Db.QueueTickets.SingleAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => update.Handle(write, default));
        await new ReopenVisitCommandHandler(t.Db, Clinician(t)).Handle(new ReopenVisitCommand(visit.Id), default);
        await update.Handle(write, default);
    }

    [Fact]
    public async Task A_doctor_cannot_start_another_doctors_appointment_or_a_cancelled_one()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        var other = await AppointmentAsync(t, d.Id + 50, p.Id, t.Clock.UtcNow);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => Start(t).Handle(new StartVisitCommand(other.Id, null, null), default));
        var cancelled = await AppointmentAsync(t, d.Id, p.Id, t.Clock.UtcNow);
        cancelled.Status = AppointmentStatus.Cancelled;
        await t.Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Start(t).Handle(new StartVisitCommand(cancelled.Id, null, null), default));
    }

    [Fact]
    public async Task Booking_refuses_the_past_and_days_of_leave_and_uses_the_service_length()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        await t.Db.SaveChangesAsync();
        t.Db.StaffLeaves.Add(new StaffLeave { HospitalId = 1, StaffMemberId = d.Id, FromDate = new(2026, 12, 1), ToDate = new(2026, 12, 2), Status = StaffLeaveStatus.Approved });
        var item = new ServiceItem { Code = "X", Name = "Kontroll", Price = 5, DurationMinutes = 10 };
        t.Db.ServiceItems.Add(item);
        await t.Db.SaveChangesAsync();

        CreateAppointmentCommand At(DateTime start) => new(null, p.Id, d.Id, null, start, null, null, item.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Book(t).Handle(At(t.Clock.UtcNow.AddHours(-2)), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Book(t).Handle(At(new DateTime(2026, 12, 2, 9, 0, 0)), default));
        var ok = await Book(t).Handle(At(new DateTime(2026, 12, 3, 9, 0, 0)), default);
        Assert.Equal(new DateTime(2026, 12, 3, 9, 10, 0), ok.ScheduledEnd);
        Assert.Equal("Drita Gashi", ok.PatientName);
    }

    [Fact]
    public async Task Moving_an_appointment_lets_a_new_reminder_go_out()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        await t.Db.SaveChangesAsync();
        var a = await AppointmentAsync(t, d.Id, p.Id, new DateTime(2026, 12, 1, 9, 0, 0));
        t.Db.OutboundMessages.Add(new OutboundMessage { Recipient = "x", Subject = "x", Body = "09:00", Kind = "AppointmentReminder", RelatedId = a.Id, PatientId = p.Id });
        await t.Db.SaveChangesAsync();

        await new UpdateAppointmentCommandHandler(t.Db, t.Facility, Clinician(t), t.Clock)
            .Handle(new UpdateAppointmentCommand(a.Id, null, d.Id, null, new DateTime(2026, 12, 1, 11, 0, 0), null, null), default);
        var old = await t.Db.OutboundMessages.SingleAsync();
        Assert.Equal(OutboundMessageStatus.Skipped, old.Status);
        Assert.Null(old.RelatedId);
    }

    [Fact]
    public async Task List_finds_by_patient_name_and_includes_the_last_day()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        await t.Db.SaveChangesAsync();
        await AppointmentAsync(t, d.Id, p.Id, new DateTime(2026, 12, 4, 15, 0, 0));
        var day = new DateTime(2026, 12, 4);
        var list = await new GetAppointmentsQueryHandler(t.Db, t.Facility, Clinician(t)).Handle(new GetAppointmentsQuery(
            new PaginationParams { Search = "Gashi" }, null, null, null, null, day, day, null), default);
        Assert.Equal("Drita Gashi", Assert.Single(list.Items).PatientName);
    }

    [Fact]
    public async Task Waiting_list_entry_is_closed_by_the_booking_and_cannot_be_doubled()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        await t.Db.SaveChangesAsync();
        var add = new AddToWaitlistCommandHandler(t.Db, Clinician(t));
        var entry = await add.Handle(new AddToWaitlistCommand(p.Id, d.Id, null, null, null, true), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => add.Handle(new AddToWaitlistCommand(p.Id, d.Id, null, null, null, false), default));

        await Book(t).Handle(new CreateAppointmentCommand(null, p.Id, d.Id, null, new DateTime(2026, 12, 3, 9, 0, 0), null, null, null, entry.Id), default);
        Assert.Empty(await new GetWaitlistQueryHandler(t.Db, Clinician(t)).Handle(new GetWaitlistQuery(), default));
    }

    [Fact]
    public async Task A_no_show_needs_the_start_time_to_have_passed()
    {
        using var t = new TestDb();
        var (d, p) = await SeedAsync(t);
        await t.Db.SaveChangesAsync();
        var a = await AppointmentAsync(t, d.Id, p.Id, t.Clock.UtcNow.AddHours(1));
        var change = new ChangeAppointmentStatusCommandHandler(t.Db, Clinician(t), t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => change.Handle(new ChangeAppointmentStatusCommand(a.Id, AppointmentStatus.NoShow), default));
        await change.Handle(new ChangeAppointmentStatusCommand(a.Id, AppointmentStatus.Cancelled, "Pacienti u sëmur"), default);
        Assert.Equal("Pacienti u sëmur", (await t.Db.Appointments.SingleAsync()).StatusReason);
    }
}
