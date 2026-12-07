using HrmsH.Application.Appointments.Calendar;
using HrmsH.Application.Appointments.Commands;
using HrmsH.Application.Common.Security;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class AppointmentCalendarTests
{
    // FakeClock: 2026-11-30 (Monday) 10:00, local = UTC. Tuesday 2026-12-01 is the test day.
    private static readonly DateTime Tue = new(2026, 12, 1);

    private sealed class UpdateSender : ISender
    {
        private readonly TestDb _t;
        public UpdateSender(TestDb t) => _t = t;
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default) => request switch
        {
            UpdateAppointmentCommand c => (Task<TResponse>)(object)new UpdateAppointmentCommandHandler(_t.Db, _t.Facility, new CurrentClinician(_t.User, _t.Db), _t.Clock).Handle(c, ct),
            _ => throw new NotSupportedException(),
        };
        public Task Send<TRequest>(TRequest request, CancellationToken ct = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static async Task<(StaffMember A, StaffMember B, int PatientId)> SeedAsync(TestDb t)
    {
        var a = new StaffMember { FullName = "Dr. Arben", StaffType = StaffType.Doctor, DepartmentId = 1, UserId = 50 };
        var b = new StaffMember { FullName = "Dr. Blerta", StaffType = StaffType.Doctor, DepartmentId = 2 };
        t.Db.StaffMembers.AddRange(a, b);
        await t.Db.SaveChangesAsync();
        foreach (var d in new[] { a, b })
            for (var dow = 1; dow <= 5; dow++)
                t.Db.DoctorWeeklyScheduleDays.Add(new DoctorWeeklyScheduleDay { StaffMemberId = d.Id, DayOfWeek = dow, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(12) });
        t.Db.DoctorVisitSettings.Add(new DoctorVisitSettings { StaffMemberId = b.Id, MinVisitDurationMinutes = 20 });
        var patient = await t.AddPatientAsync("Drita Gashi");
        await t.Db.SaveChangesAsync();
        return (a, b, patient.Id);
    }

    private static async Task<Appointment> BookAsync(TestDb t, int doctorId, int patientId, DateTime start, int minutes, AppointmentStatus status = AppointmentStatus.Pending)
    {
        var ap = new Appointment { DoctorId = doctorId, PatientId = patientId, ScheduledStart = start, ScheduledEnd = start.AddMinutes(minutes), Status = status, DepartmentId = 1 };
        t.Db.Appointments.Add(ap);
        await t.Db.SaveChangesAsync();
        return ap;
    }

    private static RescheduleAppointmentCommandHandler Reschedule(TestDb t) => new(t.Db, new UpdateSender(t), t.Clock);

    [Fact]
    public void Visible_range_rounds_out_to_whole_hours()
    {
        Assert.Equal((480, 960), AppointmentCalendar.VisibleRange([]));
        Assert.Equal((420, 780), AppointmentCalendar.VisibleRange([(new TimeSpan(7, 30, 0), new TimeSpan(12, 15, 0)), (TimeSpan.FromHours(9), TimeSpan.FromHours(10))]));
    }

    [Fact]
    public async Task Calendar_lists_doctors_with_hours_and_appointments_and_a_doctor_sees_only_themself()
    {
        using var t = new TestDb();
        var (a, b, pid) = await SeedAsync(t);
        await BookAsync(t, a.Id, pid, Tue.AddHours(9), 45);
        await BookAsync(t, b.Id, pid, Tue.AddHours(11), 20, AppointmentStatus.Cancelled);   // hidden

        var cal = await new GetAppointmentCalendarQueryHandler(t.Db, new CurrentClinician(t.User, t.Db))
            .Handle(new GetAppointmentCalendarQuery(Tue, Tue.AddDays(6), null, null, null), default);

        Assert.Equal(new[] { "Dr. Arben", "Dr. Blerta" }, cal.Doctors.Select(d => d.FullName));
        Assert.Equal(5, cal.Doctors[0].Hours.Count);                              // Tue 1st – Mon 7th: Tue–Fri and Monday
        Assert.Equal(20, cal.Doctors[1].SlotMinutes);
        Assert.Equal((480, 720), (cal.DayStartMinutes, cal.DayEndMinutes));
        var ap = Assert.Single(cal.Appointments);
        Assert.Equal("Drita Gashi", ap.PatientName);
        Assert.True(ap.CanMove);

        var doctorUser = new FakeCurrentUser { UserId = 50, Roles = { "Doctor" } };
        var own = await new GetAppointmentCalendarQueryHandler(t.Db, new CurrentClinician(doctorUser, t.Db))
            .Handle(new GetAppointmentCalendarQuery(Tue, Tue, [b.Id], null, null), default);
        Assert.Equal("Dr. Arben", Assert.Single(own.Doctors).FullName);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new GetAppointmentCalendarQueryHandler(t.Db, new CurrentClinician(t.User, t.Db))
            .Handle(new GetAppointmentCalendarQuery(Tue, Tue.AddDays(20), null, null, null), default));
    }

    [Fact]
    public async Task Moving_keeps_the_length_and_obeys_the_booking_rules()
    {
        using var t = new TestDb();
        var (a, _, pid) = await SeedAsync(t);
        var other = await t.AddPatientAsync("Other Patient");
        var first = await BookAsync(t, a.Id, pid, Tue.AddHours(9), 45);
        await BookAsync(t, a.Id, other.Id, Tue.AddHours(10), 30);

        var moved = await Reschedule(t).Handle(new RescheduleAppointmentCommand(first.Id, Tue.AddHours(8), null), default);
        Assert.Equal(Tue.AddHours(8), moved.ScheduledStart);
        Assert.Equal(Tue.AddHours(8).AddMinutes(45), moved.ScheduledEnd);

        // overlaps the 10:00 appointment, outside working hours, in the past
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reschedule(t).Handle(new RescheduleAppointmentCommand(first.Id, Tue.AddHours(9).AddMinutes(30), null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reschedule(t).Handle(new RescheduleAppointmentCommand(first.Id, Tue.AddHours(11).AddMinutes(30), null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reschedule(t).Handle(new RescheduleAppointmentCommand(first.Id, new DateTime(2026, 11, 30, 8, 0, 0), null), default));
        Assert.Equal(Tue.AddHours(8), (await t.Db.Appointments.AsNoTracking().SingleAsync(x => x.Id == first.Id)).ScheduledStart);
    }

    [Fact]
    public async Task Moving_to_another_doctor_uses_their_department_and_visit_length_and_finished_ones_stay()
    {
        using var t = new TestDb();
        var (a, b, pid) = await SeedAsync(t);
        var ap = await BookAsync(t, a.Id, pid, Tue.AddHours(9), 45);

        var moved = await Reschedule(t).Handle(new RescheduleAppointmentCommand(ap.Id, Tue.AddHours(10), b.Id), default);
        Assert.Equal(b.Id, moved.DoctorId);
        Assert.Equal(2, moved.DepartmentId);
        Assert.Equal(Tue.AddHours(10).AddMinutes(20), moved.ScheduledEnd);

        var done = await BookAsync(t, a.Id, pid, Tue.AddDays(1).AddHours(9), 30, AppointmentStatus.Completed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Reschedule(t).Handle(new RescheduleAppointmentCommand(done.Id, Tue.AddDays(1).AddHours(10), null), default));
    }
}
