using HrmsH.Domain.Common;

namespace HrmsH.Domain.Staff;

public enum StaffShiftKind
{
    Morning = 0,
    Evening = 1,
    Night = 2,
    /// <summary>Regular day work (e.g. 08–16).</summary>
    Day = 3,
    /// <summary>On call (kujdestari), usually 24 hours.</summary>
    OnCall = 4,
    Custom = 5
}

/// <summary>A planned shift of a staff member. Times are UTC; the roster shows them in the clinic's zone.</summary>
public class StaffShift : BaseEntity
{
    public int HospitalId { get; set; }
    public int StaffMemberId { get; set; }
    public StaffMember StaffMember { get; set; } = default!;
    public int? DepartmentId { get; set; }
    public StaffShiftKind Kind { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public string? Note { get; set; }
}

public enum StaffLeaveKind
{
    Annual = 0,
    Sick = 1,
    Unpaid = 2,
    Training = 3,
    Other = 4
}

public enum StaffLeaveStatus
{
    Requested = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3
}

/// <summary>Leave of a staff member over whole days (both ends included).</summary>
public class StaffLeave : BaseEntity
{
    public int HospitalId { get; set; }
    public int StaffMemberId { get; set; }
    public StaffMember StaffMember { get; set; } = default!;
    public StaffLeaveKind Kind { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public StaffLeaveStatus Status { get; set; } = StaffLeaveStatus.Requested;
    public string? Reason { get; set; }
    public DateTime RequestedAt { get; set; }
    public string? RequestedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecidedByName { get; set; }
    public string? DecisionNote { get; set; }
}
