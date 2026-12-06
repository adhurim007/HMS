using HrmsH.Domain.Common;

namespace HrmsH.Domain.Assets;

public enum RoomKind
{
    Consultation = 0,
    Procedure = 1,
    Operating = 2,
    Laboratory = 3,
    Imaging = 4,
    Ward = 5,
    Storage = 6,
    Office = 7,
    Other = 8
}

public enum RoomStatus
{
    Available = 0,
    InUse = 1,
    Cleaning = 2,
    Maintenance = 3,
    OutOfService = 4
}

/// <summary>A room of a facility (consultation room, operating theatre, storage…) with its current status.</summary>
public class Room : BaseEntity
{
    public int HospitalId { get; set; }
    public int FacilityId { get; set; }
    public int? DepartmentId { get; set; }
    public string Name { get; set; } = default!;
    public string? Code { get; set; }
    public RoomKind Kind { get; set; }
    public string? Floor { get; set; }
    public RoomStatus Status { get; set; } = RoomStatus.Available;
    public string? StatusNote { get; set; }
    public DateTime? StatusChangedAt { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum EquipmentStatus
{
    InService = 0,
    UnderMaintenance = 1,
    OutOfOrder = 2,
    /// <summary>Taken out of use for good; final.</summary>
    Retired = 3
}

/// <summary>A piece of medical or technical equipment with its inventory data and maintenance plan.</summary>
public class Equipment : BaseEntity
{
    public int HospitalId { get; set; }
    public int FacilityId { get; set; }
    public int? RoomId { get; set; }
    public Room? Room { get; set; }
    public string Name { get; set; } = default!;
    /// <summary>Inventory number, unique in the hospital.</summary>
    public string InventoryNumber { get; set; } = default!;
    public string? Category { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public DateOnly? WarrantyUntil { get; set; }
    public EquipmentStatus Status { get; set; } = EquipmentStatus.InService;
    public string? StatusNote { get; set; }
    /// <summary>Days between preventive services; null when there is no plan.</summary>
    public int? MaintenanceIntervalDays { get; set; }
    public DateOnly? LastMaintenanceOn { get; set; }
    public DateOnly? NextMaintenanceDue { get; set; }
    public string? Note { get; set; }
    public ICollection<MaintenanceRecord> MaintenanceRecords { get; set; } = new List<MaintenanceRecord>();
}

public enum MaintenanceKind
{
    Preventive = 0,
    Repair = 1,
    Calibration = 2,
    Inspection = 3
}

/// <summary>A service, repair, calibration or inspection done on a piece of equipment.</summary>
public class MaintenanceRecord : BaseEntity
{
    public int HospitalId { get; set; }
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = default!;
    public MaintenanceKind Kind { get; set; }
    public DateOnly PerformedOn { get; set; }
    /// <summary>Technician or service company.</summary>
    public string? PerformedBy { get; set; }
    public decimal? Cost { get; set; }
    public string Description { get; set; } = default!;
    public EquipmentStatus StatusAfter { get; set; }
    public DateOnly? NextDueOn { get; set; }
    public string? RecordedByName { get; set; }
}
