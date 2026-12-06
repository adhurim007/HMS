using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Staff.Roster;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Staff;
using Xunit;

namespace HrmsH.Application.Tests;

public class StaffRosterTests
{
    // Clock: Monday 2026-11-30 10:00 UTC; the clinic zone is UTC.
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private static FakeCurrentUser Manager() { var u = new FakeCurrentUser { UserId = 50, UserName = "menaxheri@test", HospitalId = 1 }; u.Roles.Add(SystemRoles.Manager); return u; }

    private static async Task<(StaffMember Nurse, StaffMember Doctor)> SeedAsync(TestDb t)
    {
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Spitali" });
        var facility = new Facility { HospitalId = 1, Name = "Qendra" };
        t.Db.Facilities.Add(facility);
        await t.Db.SaveChangesAsync();
        var nurse = new StaffMember { FullName = "Arta Gashi", StaffType = StaffType.Nurse, UserId = 7 };
        var doctor = new StaffMember { FullName = "Dr. Besnik Hoxha", StaffType = StaffType.Doctor, UserId = 8 };
        nurse.FacilityAssignments.Add(new StaffFacilityAssignment { FacilityId = facility.Id, IsPrimary = true });
        doctor.FacilityAssignments.Add(new StaffFacilityAssignment { FacilityId = facility.Id, IsPrimary = true });
        var elsewhere = new StaffMember { FullName = "Spital tjetër", StaffType = StaffType.Nurse };
        t.Db.StaffMembers.AddRange(nurse, doctor, elsewhere);
        await t.Db.SaveChangesAsync();
        return (nurse, doctor);
    }

    [Fact]
    public async Task Shifts_are_planned_without_overlaps_and_the_roster_shows_hours_and_on_call()
    {
        using var t = new TestDb();
        var (nurse, doctor) = await SeedAsync(t);
        var save = new SaveStaffShiftCommandHandler(t.Db, Manager(), t.Clock);

        var night = await save.Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday, "23:00", "07:00", StaffShiftKind.Night), default);
        var shift = t.Db.StaffShifts.Single(x => x.Id == night);
        Assert.Equal(new DateTime(2026, 11, 30, 23, 0, 0), shift.StartsAt);
        Assert.Equal(new DateTime(2026, 12, 1, 7, 0, 0), shift.EndsAt);

        // The next morning overlaps the night until 07:00.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            save.Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday.AddDays(1), "06:00", "14:00", StaffShiftKind.Morning), default));
        await save.Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday.AddDays(1), "07:00", "15:00", StaffShiftKind.Morning), default);
        await save.Handle(new SaveStaffShiftCommand(null, doctor.Id, Monday, "08:00", "08:00", StaffShiftKind.OnCall), default);

        // Only managers plan; staff of another hospital cannot be planned.
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new SaveStaffShiftCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday.AddDays(3), "07:00", "15:00", StaffShiftKind.Morning), default));
        var other = t.Db.StaffMembers.Single(s => s.FullName == "Spital tjetër");
        await Assert.ThrowsAsync<NotFoundException>(() =>
            save.Handle(new SaveStaffShiftCommand(null, other.Id, Monday, "07:00", "15:00", StaffShiftKind.Morning), default));

        var v = new SaveStaffShiftCommandValidator();
        Assert.False(v.Validate(new SaveStaffShiftCommand(null, nurse.Id, Monday, "08:00", "08:00", StaffShiftKind.Day)).IsValid);
        Assert.False(v.Validate(new SaveStaffShiftCommand(null, nurse.Id, Monday, "25:00", "08:00", StaffShiftKind.Day)).IsValid);
        Assert.True(v.Validate(new SaveStaffShiftCommand(null, nurse.Id, Monday, "7:30", "15:30", StaffShiftKind.Day)).IsValid);

        var roster = await new GetRosterQueryHandler(t.Db, Manager(), t.Clock).Handle(new GetRosterQuery(Monday), default);
        Assert.Equal(2, roster.Staff.Count);
        Assert.True(roster.CanEdit);
        var arta = roster.Staff.Single(s => s.Id == nurse.Id);
        Assert.Equal(16m, arta.Hours);
        Assert.Equal(["23:00", "07:00"], arta.Shifts.Select(s => s.Start));
        Assert.Equal(["Dr. Besnik Hoxha"], roster.Days[0].OnCall);
        Assert.Equal(2, roster.Days[0].OnShift);
    }

    [Fact]
    public async Task Leave_is_requested_by_the_person_and_approved_by_a_manager_who_clears_the_shifts()
    {
        using var t = new TestDb();
        var (nurse, _) = await SeedAsync(t);
        var manager = Manager();
        await new SaveStaffShiftCommandHandler(t.Db, manager, t.Clock)
            .Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday.AddDays(2), "07:00", "15:00", StaffShiftKind.Morning), default);

        var arta = new FakeCurrentUser { UserId = 7, UserName = "arta@test", HospitalId = 1 };
        arta.Roles.Add(SystemRoles.Nurse);
        var leave = await new RequestStaffLeaveCommandHandler(t.Db, arta, t.Clock)
            .Handle(new RequestStaffLeaveCommand(null, StaffLeaveKind.Annual, Monday.AddDays(1), Monday.AddDays(3), "Pushim vjetor"), default);
        Assert.Equal(StaffLeaveStatus.Requested, leave.Status);
        Assert.Equal(3, leave.Days);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new RequestStaffLeaveCommandHandler(t.Db, arta, t.Clock)
            .Handle(new RequestStaffLeaveCommand(null, StaffLeaveKind.Sick, Monday.AddDays(3), Monday.AddDays(4), null), default));   // overlaps

        // The nurse cannot decide; the manager must deal with the planned shift.
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new DecideStaffLeaveCommandHandler(t.Db, arta, t.Clock)
            .Handle(new DecideStaffLeaveCommand(leave.Id, true, null), default));
        var decide = new DecideStaffLeaveCommandHandler(t.Db, manager, t.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => decide.Handle(new DecideStaffLeaveCommand(leave.Id, true, null), default));
        var approved = await decide.Handle(new DecideStaffLeaveCommand(leave.Id, true, "Mirë", RemoveShifts: true), default);
        Assert.Equal(StaffLeaveStatus.Approved, approved.Status);
        Assert.Empty(t.Db.StaffShifts);

        // Planning on approved leave is refused.
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SaveStaffShiftCommandHandler(t.Db, manager, t.Clock)
            .Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday.AddDays(2), "15:00", "23:00", StaffShiftKind.Evening), default));

        // The nurse sees only her own leaves; she can withdraw it while it has not ended.
        var mine = await new GetStaffLeavesQueryHandler(t.Db, arta).Handle(new GetStaffLeavesQuery(), default);
        Assert.Single(mine);
        await new CancelStaffLeaveCommandHandler(t.Db, arta, t.Clock).Handle(new CancelStaffLeaveCommand(leave.Id), default);
        Assert.Equal(StaffLeaveStatus.Cancelled, t.Db.StaffLeaves.Single().Status);

        Assert.False(new DecideStaffLeaveCommandValidator().Validate(new DecideStaffLeaveCommand(1, false, "")).IsValid);
        Assert.False(new RequestStaffLeaveCommandValidator().Validate(new RequestStaffLeaveCommand(null, StaffLeaveKind.Annual, Monday, Monday.AddDays(-1), null)).IsValid);
    }

    [Fact]
    public async Task A_week_is_copied_to_the_next_skipping_what_would_clash()
    {
        using var t = new TestDb();
        var (nurse, doctor) = await SeedAsync(t);
        var manager = Manager();
        var save = new SaveStaffShiftCommandHandler(t.Db, manager, t.Clock);
        await save.Handle(new SaveStaffShiftCommand(null, nurse.Id, Monday, "07:00", "15:00", StaffShiftKind.Morning), default);
        await save.Handle(new SaveStaffShiftCommand(null, doctor.Id, Monday.AddDays(1), "08:00", "16:00", StaffShiftKind.Day), default);
        // Next Tuesday the doctor already has an evening shift that the copy would overlap.
        await save.Handle(new SaveStaffShiftCommand(null, doctor.Id, Monday.AddDays(8), "15:00", "23:00", StaffShiftKind.Evening), default);

        var result = await new CopyRosterWeekCommandHandler(t.Db, manager, t.Clock).Handle(new CopyRosterWeekCommand(Monday, Monday.AddDays(7)), default);
        Assert.Equal(1, result.Copied);
        Assert.Equal(1, result.Skipped);
        Assert.Contains(t.Db.StaffShifts, s => s.StaffMemberId == nurse.Id && s.StartsAt == new DateTime(2026, 12, 7, 7, 0, 0));

        Assert.False(new CopyRosterWeekCommandValidator().Validate(new CopyRosterWeekCommand(Monday, Monday.AddDays(3))).IsValid);
    }
}
