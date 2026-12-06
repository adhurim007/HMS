using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Assets;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Assets;

// ───────────────────────────── shared ─────────────────────────────

internal static class AssetRules
{
    public static bool Manages(ICurrentUserService u) =>
        u.IsSuperAdmin || u.IsInRole(SystemRoles.HospitalAdmin) || u.IsInRole(SystemRoles.Manager);

    public static void EnsureManager(ICurrentUserService u)
    {
        if (!Manages(u)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
    }

    public static int HospitalOf(ICurrentUserService u) =>
        u.HospitalId ?? throw new InvalidOperationException(Tr.T("Choose a hospital first."));

    public static DateOnly Today(IDateTime clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, clock.LocalTimeZone));

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static async Task EnsureFacilityAsync(IHrmsDbContext db, int facilityId, int hospitalId, CancellationToken ct)
    {
        if (!await db.Facilities.AnyAsync(f => f.Id == facilityId && f.HospitalId == hospitalId, ct))
            throw new NotFoundException(Tr.T("Facility not found."));
    }

    /// <summary>Plain date arithmetic for the next preventive service.</summary>
    public static DateOnly? NextDue(DateOnly? from, int? intervalDays) =>
        from is DateOnly d && intervalDays is int n and > 0 ? d.AddDays(n) : null;
}

// ───────────────────────────── rooms ─────────────────────────────

public sealed record RoomDto(int Id, int FacilityId, string FacilityName, int? DepartmentId, string? DepartmentName, string Name, string? Code,
    RoomKind Kind, string? Floor, RoomStatus Status, string? StatusNote, DateTime? StatusChangedAt, string? Note, bool IsActive, int EquipmentCount);

public sealed record GetRoomsQuery(int? FacilityId = null, bool IncludeInactive = false) : IRequest<IReadOnlyList<RoomDto>>;

public sealed class GetRoomsQueryHandler : IRequestHandler<GetRoomsQuery, IReadOnlyList<RoomDto>>
{
    private readonly IHrmsDbContext _db;
    public GetRoomsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<RoomDto>> Handle(GetRoomsQuery r, CancellationToken ct)
    {
        var q = _db.Rooms.AsNoTracking();
        if (r.FacilityId is int f) q = q.Where(x => x.FacilityId == f);
        if (!r.IncludeInactive) q = q.Where(x => x.IsActive);
        return await q.OrderBy(x => x.FacilityId).ThenBy(x => x.Floor).ThenBy(x => x.Name)
            .Select(x => new RoomDto(x.Id, x.FacilityId,
                _db.Facilities.Where(f => f.Id == x.FacilityId).Select(f => f.Name).FirstOrDefault() ?? "",
                x.DepartmentId, _db.Departments.Where(d => d.Id == x.DepartmentId).Select(d => d.Name).FirstOrDefault(),
                x.Name, x.Code, x.Kind, x.Floor, x.Status, x.StatusNote, x.StatusChangedAt, x.Note, x.IsActive,
                _db.Equipment.Count(e => e.RoomId == x.Id && e.Status != EquipmentStatus.Retired)))
            .ToListAsync(ct);
    }
}

public sealed record SaveRoomCommand(int? Id, int FacilityId, int? DepartmentId, string Name, string? Code, RoomKind Kind,
    string? Floor, string? Note, bool IsActive = true) : IRequest<int>;

public sealed class SaveRoomCommandValidator : AbstractValidator<SaveRoomCommand>
{
    public SaveRoomCommandValidator()
    {
        RuleFor(x => x.FacilityId).GreaterThan(0).WithMessage("Choose the facility.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Write the room name.").MaximumLength(150);
        RuleFor(x => x.Code).MaximumLength(30);
        RuleFor(x => x.Floor).MaximumLength(30);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Kind).IsInEnum();
    }
}

public sealed class SaveRoomCommandHandler : IRequestHandler<SaveRoomCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public SaveRoomCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task<int> Handle(SaveRoomCommand r, CancellationToken ct)
    {
        AssetRules.EnsureManager(_user);
        var hospitalId = AssetRules.HospitalOf(_user);
        await AssetRules.EnsureFacilityAsync(_db, r.FacilityId, hospitalId, ct);
        if (r.DepartmentId is int dep && !await _db.Departments.AnyAsync(d => d.Id == dep && d.FacilityId == r.FacilityId, ct))
            throw new NotFoundException(Tr.T("Department not found."));

        var code = AssetRules.Clean(r.Code)?.ToUpperInvariant();
        var name = r.Name.Trim();
        if (await _db.Rooms.AnyAsync(x => x.FacilityId == r.FacilityId && x.Id != r.Id &&
                                          (x.Name == name || (code != null && x.Code == code)), ct))
            throw new InvalidOperationException(Tr.T("A room with this name or code already exists in the facility."));

        Room room;
        if (r.Id is int id)
        {
            room = await _db.Rooms.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException(Tr.T("Room not found."));
            if (room.FacilityId != r.FacilityId && await _db.Equipment.AnyAsync(e => e.RoomId == id && e.Status != EquipmentStatus.Retired, ct))
                throw new InvalidOperationException(Tr.T("Move the equipment out of the room before moving it to another facility."));
        }
        else
        {
            room = new Room { HospitalId = hospitalId };
            _db.Rooms.Add(room);
        }

        room.FacilityId = r.FacilityId;
        room.DepartmentId = r.DepartmentId;
        room.Name = name;
        room.Code = code;
        room.Kind = r.Kind;
        room.Floor = AssetRules.Clean(r.Floor);
        room.Note = AssetRules.Clean(r.Note);
        room.IsActive = r.IsActive;
        await _db.SaveChangesAsync(ct);
        return room.Id;
    }
}

public sealed record SetRoomStatusCommand(int Id, RoomStatus Status, string? Note) : IRequest;

public sealed class SetRoomStatusCommandValidator : AbstractValidator<SetRoomStatusCommand>
{
    public SetRoomStatusCommandValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.Note).NotEmpty().When(x => x.Status is RoomStatus.Maintenance or RoomStatus.OutOfService)
            .WithMessage("Write why the room is out of use.");
    }
}

public sealed class SetRoomStatusCommandHandler : IRequestHandler<SetRoomStatusCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public SetRoomStatusCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    /// <summary>Any staff member can mark a room as in use or being cleaned; taking it out of use is for managers.</summary>
    public async Task Handle(SetRoomStatusCommand r, CancellationToken ct)
    {
        if (r.Status is RoomStatus.Maintenance or RoomStatus.OutOfService) AssetRules.EnsureManager(_user);
        var room = await _db.Rooms.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Room not found."));
        if (!room.IsActive) throw new InvalidOperationException(Tr.T("The room is inactive."));
        if (room.Status is RoomStatus.Maintenance or RoomStatus.OutOfService && !AssetRules.Manages(_user))
            throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        room.Status = r.Status;
        room.StatusNote = AssetRules.Clean(r.Note);
        room.StatusChangedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}

// ───────────────────────────── equipment ─────────────────────────────

public sealed record EquipmentDto(int Id, int FacilityId, string FacilityName, int? RoomId, string? RoomName, string Name, string InventoryNumber,
    string? Category, string? Manufacturer, string? Model, string? SerialNumber, DateOnly? PurchaseDate, DateOnly? WarrantyUntil,
    EquipmentStatus Status, string? StatusNote, int? MaintenanceIntervalDays, DateOnly? LastMaintenanceOn, DateOnly? NextMaintenanceDue,
    int? DueInDays, bool IsOverdue, bool WarrantyActive, string? Note);

public sealed record GetEquipmentQuery(int? FacilityId = null, int? RoomId = null, EquipmentStatus? Status = null, string? Search = null,
    int? DueWithinDays = null, bool IncludeRetired = false) : IRequest<IReadOnlyList<EquipmentDto>>;

public sealed class GetEquipmentQueryHandler : IRequestHandler<GetEquipmentQuery, IReadOnlyList<EquipmentDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public GetEquipmentQueryHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<IReadOnlyList<EquipmentDto>> Handle(GetEquipmentQuery r, CancellationToken ct)
    {
        var today = AssetRules.Today(_clock);
        var q = _db.Equipment.AsNoTracking();
        if (r.FacilityId is int f) q = q.Where(x => x.FacilityId == f);
        if (r.RoomId is int room) q = q.Where(x => x.RoomId == room);
        if (r.Status is EquipmentStatus s) q = q.Where(x => x.Status == s);
        else if (!r.IncludeRetired) q = q.Where(x => x.Status != EquipmentStatus.Retired);
        if (AssetRules.Clean(r.Search) is string term)
            q = q.Where(x => x.Name.Contains(term) || x.InventoryNumber.Contains(term) || (x.SerialNumber != null && x.SerialNumber.Contains(term))
                             || (x.Category != null && x.Category.Contains(term)));
        if (r.DueWithinDays is int days)
        {
            var limit = today.AddDays(Math.Max(0, days));
            q = q.Where(x => x.Status != EquipmentStatus.Retired && x.NextMaintenanceDue != null && x.NextMaintenanceDue <= limit);
        }

        var rows = await q.OrderBy(x => x.NextMaintenanceDue == null).ThenBy(x => x.NextMaintenanceDue).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id, x.FacilityId,
                FacilityName = _db.Facilities.Where(fa => fa.Id == x.FacilityId).Select(fa => fa.Name).FirstOrDefault() ?? "",
                x.RoomId, RoomName = x.Room != null ? x.Room.Name : null,
                x.Name, x.InventoryNumber, x.Category, x.Manufacturer, x.Model, x.SerialNumber, x.PurchaseDate, x.WarrantyUntil,
                x.Status, x.StatusNote, x.MaintenanceIntervalDays, x.LastMaintenanceOn, x.NextMaintenanceDue, x.Note
            }).ToListAsync(ct);

        return rows.Select(x =>
        {
            int? due = x.NextMaintenanceDue is DateOnly d ? d.DayNumber - today.DayNumber : null;
            return new EquipmentDto(x.Id, x.FacilityId, x.FacilityName, x.RoomId, x.RoomName, x.Name, x.InventoryNumber, x.Category,
                x.Manufacturer, x.Model, x.SerialNumber, x.PurchaseDate, x.WarrantyUntil, x.Status, x.StatusNote, x.MaintenanceIntervalDays,
                x.LastMaintenanceOn, x.NextMaintenanceDue, due, x.Status != EquipmentStatus.Retired && due < 0,
                x.WarrantyUntil is DateOnly w && w >= today, x.Note);
        }).ToList();
    }
}

public sealed record SaveEquipmentCommand(int? Id, int FacilityId, int? RoomId, string Name, string InventoryNumber, string? Category,
    string? Manufacturer, string? Model, string? SerialNumber, DateOnly? PurchaseDate, DateOnly? WarrantyUntil,
    int? MaintenanceIntervalDays, DateOnly? NextMaintenanceDue, string? Note) : IRequest<int>;

public sealed class SaveEquipmentCommandValidator : AbstractValidator<SaveEquipmentCommand>
{
    public SaveEquipmentCommandValidator()
    {
        RuleFor(x => x.FacilityId).GreaterThan(0).WithMessage("Choose the facility.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("Write the equipment name.").MaximumLength(200);
        RuleFor(x => x.InventoryNumber).NotEmpty().WithMessage("Write the inventory number.").MaximumLength(50);
        RuleFor(x => x.Category).MaximumLength(100);
        RuleFor(x => x.Manufacturer).MaximumLength(150);
        RuleFor(x => x.Model).MaximumLength(150);
        RuleFor(x => x.SerialNumber).MaximumLength(100);
        RuleFor(x => x.Note).MaximumLength(1000);
        RuleFor(x => x.MaintenanceIntervalDays).InclusiveBetween(1, 3650)
            .When(x => x.MaintenanceIntervalDays.HasValue).WithMessage("The maintenance interval must be between 1 and 3650 days.");
        RuleFor(x => x.WarrantyUntil).GreaterThanOrEqualTo(x => x.PurchaseDate)
            .When(x => x.WarrantyUntil.HasValue && x.PurchaseDate.HasValue).WithMessage("The warranty cannot end before the purchase date.");
    }
}

public sealed class SaveEquipmentCommandHandler : IRequestHandler<SaveEquipmentCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public SaveEquipmentCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<int> Handle(SaveEquipmentCommand r, CancellationToken ct)
    {
        AssetRules.EnsureManager(_user);
        var hospitalId = AssetRules.HospitalOf(_user);
        var today = AssetRules.Today(_clock);
        await AssetRules.EnsureFacilityAsync(_db, r.FacilityId, hospitalId, ct);
        if (r.RoomId is int roomId && !await _db.Rooms.AnyAsync(x => x.Id == roomId && x.FacilityId == r.FacilityId, ct))
            throw new NotFoundException(Tr.T("The room is not in the chosen facility."));
        if (r.PurchaseDate > today) throw new InvalidOperationException(Tr.T("The purchase date cannot be in the future."));

        var inventory = r.InventoryNumber.Trim().ToUpperInvariant();
        if (await _db.Equipment.AnyAsync(x => x.InventoryNumber == inventory && x.Id != r.Id, ct))
            throw new InvalidOperationException(Tr.F("Inventory number {0} is already used.", inventory));

        Equipment e;
        if (r.Id is int id)
        {
            e = await _db.Equipment.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException(Tr.T("Equipment not found."));
            if (e.Status == EquipmentStatus.Retired) throw new InvalidOperationException(Tr.T("Retired equipment cannot be changed."));
        }
        else
        {
            e = new Equipment { HospitalId = hospitalId };
            _db.Equipment.Add(e);
        }

        var intervalChanged = e.MaintenanceIntervalDays != r.MaintenanceIntervalDays;
        e.FacilityId = r.FacilityId;
        e.RoomId = r.RoomId;
        e.Name = r.Name.Trim();
        e.InventoryNumber = inventory;
        e.Category = AssetRules.Clean(r.Category);
        e.Manufacturer = AssetRules.Clean(r.Manufacturer);
        e.Model = AssetRules.Clean(r.Model);
        e.SerialNumber = AssetRules.Clean(r.SerialNumber);
        e.PurchaseDate = r.PurchaseDate;
        e.WarrantyUntil = r.WarrantyUntil;
        e.MaintenanceIntervalDays = r.MaintenanceIntervalDays;
        e.Note = AssetRules.Clean(r.Note);

        // An explicit date wins; otherwise a new or changed plan counts from the last service (or purchase, or today).
        if (r.NextMaintenanceDue is DateOnly next) e.NextMaintenanceDue = next;
        else if (r.MaintenanceIntervalDays is null) e.NextMaintenanceDue = null;
        else if (intervalChanged || e.NextMaintenanceDue is null)
            e.NextMaintenanceDue = AssetRules.NextDue(e.LastMaintenanceOn ?? r.PurchaseDate ?? today, r.MaintenanceIntervalDays);

        await _db.SaveChangesAsync(ct);
        return e.Id;
    }
}

public sealed record SetEquipmentStatusCommand(int Id, EquipmentStatus Status, string? Note) : IRequest;

public sealed class SetEquipmentStatusCommandValidator : AbstractValidator<SetEquipmentStatusCommand>
{
    public SetEquipmentStatusCommandValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.Note).NotEmpty().When(x => x.Status != EquipmentStatus.InService)
            .WithMessage("Write the reason for the status.");
    }
}

public sealed class SetEquipmentStatusCommandHandler : IRequestHandler<SetEquipmentStatusCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public SetEquipmentStatusCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    /// <summary>Any staff member can report a fault (out of order); other changes are for managers. Retiring is final.</summary>
    public async Task Handle(SetEquipmentStatusCommand r, CancellationToken ct)
    {
        if (r.Status != EquipmentStatus.OutOfOrder) AssetRules.EnsureManager(_user);
        var e = await _db.Equipment.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Equipment not found."));
        if (e.Status == EquipmentStatus.Retired) throw new InvalidOperationException(Tr.T("Retired equipment cannot be changed."));
        e.Status = r.Status;
        e.StatusNote = AssetRules.Clean(r.Note);
        if (r.Status == EquipmentStatus.Retired) e.NextMaintenanceDue = null;
        await _db.SaveChangesAsync(ct);
    }
}

// ───────────────────────────── maintenance ─────────────────────────────

public sealed record MaintenanceRecordDto(int Id, int EquipmentId, MaintenanceKind Kind, DateOnly PerformedOn, string? PerformedBy, decimal? Cost,
    string Description, EquipmentStatus StatusAfter, DateOnly? NextDueOn, string? RecordedByName, DateTime CreatedAt);

public sealed record RecordMaintenanceCommand(int EquipmentId, MaintenanceKind Kind, DateOnly PerformedOn, string? PerformedBy, decimal? Cost,
    string Description, EquipmentStatus StatusAfter = EquipmentStatus.InService, DateOnly? NextDueOn = null) : IRequest<MaintenanceRecordDto>;

public sealed class RecordMaintenanceCommandValidator : AbstractValidator<RecordMaintenanceCommand>
{
    public RecordMaintenanceCommandValidator()
    {
        RuleFor(x => x.EquipmentId).GreaterThan(0);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.PerformedBy).MaximumLength(200);
        RuleFor(x => x.Description).NotEmpty().WithMessage("Describe the work done.").MaximumLength(2000);
        RuleFor(x => x.Cost).GreaterThanOrEqualTo(0).When(x => x.Cost.HasValue).WithMessage("The cost cannot be negative.");
        RuleFor(x => x.StatusAfter).IsInEnum()
            .Must(s => s != EquipmentStatus.Retired).WithMessage("Retire equipment from its status, not from a maintenance record.");
        RuleFor(x => x.NextDueOn).GreaterThan(x => x.PerformedOn).When(x => x.NextDueOn.HasValue)
            .WithMessage("The next service must be after this one.");
    }
}

public sealed class RecordMaintenanceCommandHandler : IRequestHandler<RecordMaintenanceCommand, MaintenanceRecordDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public RecordMaintenanceCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<MaintenanceRecordDto> Handle(RecordMaintenanceCommand r, CancellationToken ct)
    {
        AssetRules.EnsureManager(_user);
        var today = AssetRules.Today(_clock);
        if (r.PerformedOn > today) throw new InvalidOperationException(Tr.T("Maintenance cannot be recorded for a future date."));
        var e = await _db.Equipment.FirstOrDefaultAsync(x => x.Id == r.EquipmentId, ct) ?? throw new NotFoundException(Tr.T("Equipment not found."));
        if (e.Status == EquipmentStatus.Retired) throw new InvalidOperationException(Tr.T("Retired equipment cannot be changed."));
        if (e.PurchaseDate is DateOnly bought && r.PerformedOn < bought)
            throw new InvalidOperationException(Tr.T("Maintenance cannot be dated before the purchase."));

        var record = new MaintenanceRecord
        {
            HospitalId = e.HospitalId, EquipmentId = e.Id, Kind = r.Kind, PerformedOn = r.PerformedOn,
            PerformedBy = AssetRules.Clean(r.PerformedBy), Cost = r.Cost, Description = r.Description.Trim(),
            StatusAfter = r.StatusAfter, NextDueOn = r.NextDueOn, RecordedByName = _user.UserName
        };
        _db.MaintenanceRecords.Add(record);

        // Only the latest service moves the plan; an older record entered late is history only.
        if (e.LastMaintenanceOn is null || r.PerformedOn >= e.LastMaintenanceOn)
        {
            e.LastMaintenanceOn = r.PerformedOn;
            e.Status = r.StatusAfter;
            e.StatusNote = r.StatusAfter == EquipmentStatus.InService ? null : record.Description;
            if (r.NextDueOn is DateOnly next) e.NextMaintenanceDue = next;
            else if (r.Kind != MaintenanceKind.Repair) e.NextMaintenanceDue = AssetRules.NextDue(r.PerformedOn, e.MaintenanceIntervalDays) ?? e.NextMaintenanceDue;
            record.NextDueOn = e.NextMaintenanceDue;
        }

        await _db.SaveChangesAsync(ct);
        return new MaintenanceRecordDto(record.Id, record.EquipmentId, record.Kind, record.PerformedOn, record.PerformedBy, record.Cost,
            record.Description, record.StatusAfter, record.NextDueOn, record.RecordedByName, record.CreatedAt);
    }
}

public sealed record GetMaintenanceHistoryQuery(int EquipmentId) : IRequest<IReadOnlyList<MaintenanceRecordDto>>;

public sealed class GetMaintenanceHistoryQueryHandler : IRequestHandler<GetMaintenanceHistoryQuery, IReadOnlyList<MaintenanceRecordDto>>
{
    private readonly IHrmsDbContext _db;
    public GetMaintenanceHistoryQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<MaintenanceRecordDto>> Handle(GetMaintenanceHistoryQuery r, CancellationToken ct)
    {
        if (!await _db.Equipment.AnyAsync(x => x.Id == r.EquipmentId, ct)) throw new NotFoundException(Tr.T("Equipment not found."));
        return await _db.MaintenanceRecords.AsNoTracking().Where(x => x.EquipmentId == r.EquipmentId)
            .OrderByDescending(x => x.PerformedOn).ThenByDescending(x => x.Id)
            .Select(x => new MaintenanceRecordDto(x.Id, x.EquipmentId, x.Kind, x.PerformedOn, x.PerformedBy, x.Cost, x.Description,
                x.StatusAfter, x.NextDueOn, x.RecordedByName, x.CreatedAt))
            .ToListAsync(ct);
    }
}

// ───────────────────────────── summary ─────────────────────────────

public sealed record AssetsSummaryDto(int Rooms, int RoomsAvailable, int RoomsOutOfUse, int Equipment, int EquipmentOutOfOrder,
    int MaintenanceOverdue, int MaintenanceDueSoon, int WarrantiesEndingSoon, bool CanManage);

public sealed record GetAssetsSummaryQuery(int DueSoonDays = 30) : IRequest<AssetsSummaryDto>;

public sealed class GetAssetsSummaryQueryHandler : IRequestHandler<GetAssetsSummaryQuery, AssetsSummaryDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetAssetsSummaryQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<AssetsSummaryDto> Handle(GetAssetsSummaryQuery r, CancellationToken ct)
    {
        var today = AssetRules.Today(_clock);
        var soon = today.AddDays(Math.Clamp(r.DueSoonDays, 1, 365));
        var rooms = _db.Rooms.AsNoTracking().Where(x => x.IsActive);
        var equipment = _db.Equipment.AsNoTracking().Where(x => x.Status != EquipmentStatus.Retired);
        return new AssetsSummaryDto(
            await rooms.CountAsync(ct),
            await rooms.CountAsync(x => x.Status == RoomStatus.Available, ct),
            await rooms.CountAsync(x => x.Status == RoomStatus.Maintenance || x.Status == RoomStatus.OutOfService, ct),
            await equipment.CountAsync(ct),
            await equipment.CountAsync(x => x.Status == EquipmentStatus.OutOfOrder, ct),
            await equipment.CountAsync(x => x.NextMaintenanceDue != null && x.NextMaintenanceDue < today, ct),
            await equipment.CountAsync(x => x.NextMaintenanceDue != null && x.NextMaintenanceDue >= today && x.NextMaintenanceDue <= soon, ct),
            await equipment.CountAsync(x => x.WarrantyUntil != null && x.WarrantyUntil >= today && x.WarrantyUntil <= soon, ct),
            AssetRules.Manages(_user));
    }
}
