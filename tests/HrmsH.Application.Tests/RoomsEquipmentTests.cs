using HrmsH.Application.Assets;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Assets;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Organization;
using Xunit;

namespace HrmsH.Application.Tests;

public class RoomsEquipmentTests
{
    // Clock: 2026-11-30 (UTC zone).
    private static readonly DateOnly Today = new(2026, 11, 30);

    private static FakeCurrentUser Manager() { var u = new FakeCurrentUser { UserId = 50, UserName = "menaxheri@test", HospitalId = 1 }; u.Roles.Add(SystemRoles.Manager); return u; }

    private static async Task<(int Facility, int OtherFacility)> SeedAsync(TestDb t)
    {
        t.Db.Hospitals.Add(new Hospital { Id = 1, Name = "Spitali" });
        t.Db.Hospitals.Add(new Hospital { Id = 2, Name = "Tjetri" });
        var f = new Facility { HospitalId = 1, Name = "Qendra" };
        var other = new Facility { HospitalId = 2, Name = "Jashtë" };
        t.Db.Facilities.AddRange(f, other);
        await t.Db.SaveChangesAsync();
        return (f.Id, other.Id);
    }

    [Fact]
    public async Task Rooms_are_unique_per_facility_and_only_managers_take_them_out_of_use()
    {
        using var t = new TestDb();
        var (facility, other) = await SeedAsync(t);
        var save = new SaveRoomCommandHandler(t.Db, Manager());

        var id = await save.Handle(new SaveRoomCommand(null, facility, null, "Kabineti 1", "k1", RoomKind.Consultation, "1", null), default);
        Assert.Equal("K1", t.Db.Rooms.Single().Code);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            save.Handle(new SaveRoomCommand(null, facility, null, "Kabineti tjetër", "K1", RoomKind.Consultation, null, null), default));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            save.Handle(new SaveRoomCommand(null, other, null, "Salla", null, RoomKind.Operating, null, null), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new SaveRoomCommandHandler(t.Db, t.User)
            .Handle(new SaveRoomCommand(null, facility, null, "Salla", null, RoomKind.Operating, null, null), default));

        // Any staff member marks cleaning; maintenance is for managers and needs a reason.
        await new SetRoomStatusCommandHandler(t.Db, t.User, t.Clock).Handle(new SetRoomStatusCommand(id, RoomStatus.Cleaning, null), default);
        Assert.Equal(RoomStatus.Cleaning, t.Db.Rooms.Single().Status);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new SetRoomStatusCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new SetRoomStatusCommand(id, RoomStatus.Maintenance, "Lyerje"), default));
        await new SetRoomStatusCommandHandler(t.Db, Manager(), t.Clock).Handle(new SetRoomStatusCommand(id, RoomStatus.Maintenance, "Lyerje"), default);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new SetRoomStatusCommandHandler(t.Db, t.User, t.Clock)
            .Handle(new SetRoomStatusCommand(id, RoomStatus.Available, null), default));
        Assert.False(new SetRoomStatusCommandValidator().Validate(new SetRoomStatusCommand(id, RoomStatus.OutOfService, " ")).IsValid);
        Assert.False(new SaveRoomCommandValidator().Validate(new SaveRoomCommand(null, facility, null, "", null, RoomKind.Other, null, null)).IsValid);

        var rooms = await new GetRoomsQueryHandler(t.Db).Handle(new GetRoomsQuery(), default);
        Assert.Equal("Qendra", Assert.Single(rooms).FacilityName);
    }

    [Fact]
    public async Task Equipment_plan_follows_the_latest_service_and_the_due_list_shows_overdue_first()
    {
        using var t = new TestDb();
        var (facility, _) = await SeedAsync(t);
        var manager = Manager();
        var room = await new SaveRoomCommandHandler(t.Db, manager)
            .Handle(new SaveRoomCommand(null, facility, null, "Salla e operacioneve", "SO", RoomKind.Operating, null, null), default);
        var save = new SaveEquipmentCommandHandler(t.Db, manager, t.Clock);

        var monitor = await save.Handle(new SaveEquipmentCommand(null, facility, room, "Monitor vitalesh", "inv-001", "Monitorim", "Philips", "MX450",
            "SN1", new DateOnly(2026, 1, 10), new DateOnly(2028, 1, 10), 180, null, null), default);
        var m = t.Db.Equipment.Single(x => x.Id == monitor);
        Assert.Equal("INV-001", m.InventoryNumber);
        Assert.Equal(new DateOnly(2026, 7, 9), m.NextMaintenanceDue);   // purchase + 180 days, already overdue

        await save.Handle(new SaveEquipmentCommand(null, facility, null, "Defibrilator", "INV-002", null, null, null, null,
            null, null, 365, Today.AddDays(10), null), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => save.Handle(new SaveEquipmentCommand(null, facility, null, "Kopje", "inv-001",
            null, null, null, null, null, null, null, null, null), default));

        var due = await new GetEquipmentQueryHandler(t.Db, t.Clock).Handle(new GetEquipmentQuery(DueWithinDays: 30), default);
        Assert.Equal(["INV-001", "INV-002"], due.Select(d => d.InventoryNumber));
        Assert.True(due[0].IsOverdue);
        Assert.Equal(10, due[1].DueInDays);
        Assert.True(due[0].WarrantyActive);
        Assert.Equal("Salla e operacioneve", due[0].RoomName);

        // A preventive service today moves the plan; an older record entered late does not.
        var record = new RecordMaintenanceCommandHandler(t.Db, manager, t.Clock);
        var done = await record.Handle(new RecordMaintenanceCommand(monitor, MaintenanceKind.Preventive, Today, "Servisi MedTek", 120m, "Kontroll i plotë"), default);
        Assert.Equal(Today.AddDays(180), done.NextDueOn);
        await record.Handle(new RecordMaintenanceCommand(monitor, MaintenanceKind.Calibration, Today.AddDays(-30), null, null, "Kalibrim i vonuar"), default);
        m = t.Db.Equipment.Single(x => x.Id == monitor);
        Assert.Equal(Today, m.LastMaintenanceOn);
        Assert.Equal(Today.AddDays(180), m.NextMaintenanceDue);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            record.Handle(new RecordMaintenanceCommand(monitor, MaintenanceKind.Repair, Today.AddDays(1), null, null, "E ardhmja"), default));
        Assert.Equal(2, (await new GetMaintenanceHistoryQueryHandler(t.Db).Handle(new GetMaintenanceHistoryQuery(monitor), default)).Count);

        // Anyone reports a fault; a repair that leaves it out of order keeps the plan; retiring is final.
        await new SetEquipmentStatusCommandHandler(t.Db, t.User).Handle(new SetEquipmentStatusCommand(monitor, EquipmentStatus.OutOfOrder, "Nuk ndizet"), default);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new SetEquipmentStatusCommandHandler(t.Db, t.User)
            .Handle(new SetEquipmentStatusCommand(monitor, EquipmentStatus.InService, null), default));
        await record.Handle(new RecordMaintenanceCommand(monitor, MaintenanceKind.Repair, Today, "Servisi", 40m, "Pritet pjesa", EquipmentStatus.OutOfOrder), default);
        m = t.Db.Equipment.Single(x => x.Id == monitor);
        Assert.Equal(EquipmentStatus.OutOfOrder, m.Status);
        Assert.Equal(Today.AddDays(180), m.NextMaintenanceDue);

        await new SetEquipmentStatusCommandHandler(t.Db, manager).Handle(new SetEquipmentStatusCommand(monitor, EquipmentStatus.Retired, "E pariparueshme"), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SetEquipmentStatusCommandHandler(t.Db, manager)
            .Handle(new SetEquipmentStatusCommand(monitor, EquipmentStatus.InService, null), default));
        Assert.Null(t.Db.Equipment.Single(x => x.Id == monitor).NextMaintenanceDue);

        var summary = await new GetAssetsSummaryQueryHandler(t.Db, manager, t.Clock).Handle(new GetAssetsSummaryQuery(), default);
        Assert.Equal(1, summary.Equipment);
        Assert.Equal(1, summary.MaintenanceDueSoon);
        Assert.Equal(0, summary.MaintenanceOverdue);

        var v = new RecordMaintenanceCommandValidator();
        Assert.False(v.Validate(new RecordMaintenanceCommand(1, MaintenanceKind.Preventive, Today, null, -1m, "x")).IsValid);
        Assert.False(v.Validate(new RecordMaintenanceCommand(1, MaintenanceKind.Preventive, Today, null, null, "x", EquipmentStatus.Retired)).IsValid);
        Assert.False(v.Validate(new RecordMaintenanceCommand(1, MaintenanceKind.Preventive, Today, null, null, "x", NextDueOn: Today)).IsValid);
        Assert.False(new SaveEquipmentCommandValidator().Validate(new SaveEquipmentCommand(null, facility, null, "X", "1", null, null, null, null,
            Today, Today.AddDays(-1), 0, null, null)).IsValid);
    }
}
