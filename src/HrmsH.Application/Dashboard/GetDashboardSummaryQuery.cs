using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;
using HrmsH.Application.Pharmacy.Stock;

namespace HrmsH.Application.Dashboard;

public sealed record GetDashboardSummaryQuery : IRequest<DashboardSummaryDto>;

public sealed class DashboardSummaryDto
{
    public DateTime GeneratedAtUtc { get; init; }

    // Clinical / front desk
    public int PatientsTotal { get; init; }
    public int NewPatientsToday { get; init; }
    public int AppointmentsToday { get; init; }
    public int AppointmentsPendingToday { get; init; }
    public int AppointmentsCompletedToday { get; init; }
    public int AppointmentsNoShowToday { get; init; }
    public int VisitsToday { get; init; }
    public int LabOrdersOpen { get; init; }
    public int LabOrdersUrgentOpen { get; init; }
    public int InpatientsCurrent { get; init; }
    /// <summary>Admitted patients whose latest NEWS2 risk is medium or high (urgent review).</summary>
    public int InpatientsAtRisk { get; init; }

    // Finance (null when the user may not see money figures)
    public decimal? RevenueToday { get; init; }
    public decimal? OutstandingAmount { get; init; }
    public int? OutstandingInvoices { get; init; }
    public IReadOnlyList<DailyAmountDto>? RevenueLast14Days { get; init; }
    public IReadOnlyList<MethodAmountDto>? RevenueTodayByMethod { get; init; }

    // Pharmacy
    public int? BatchesExpiringIn30Days { get; init; }
    public int? ExpiredBatchesWithStock { get; init; }
    public int? PrescriptionsAwaitingDispense { get; init; }
    public int? LowStockProducts { get; init; }

    // Doctor
    public IReadOnlyList<DashboardAppointmentDto>? MyAppointmentsToday { get; init; }

    // Cash register
    public bool? HasOpenCashShift { get; init; }
}

public sealed record DailyAmountDto(DateTime Date, decimal Amount);
public sealed record MethodAmountDto(string Method, decimal Amount);

public sealed class DashboardAppointmentDto
{
    public int Id { get; init; }
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public DateTime ScheduledStart { get; init; }
    public AppointmentStatus Status { get; init; }
    public string? Reason { get; init; }
}

/// <summary>
/// One round-trip summary for the home dashboard. Sections are filled according to the user's roles,
/// and every figure respects the active facility.
/// </summary>
public sealed class GetDashboardSummaryQueryHandler : IRequestHandler<GetDashboardSummaryQuery, DashboardSummaryDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetDashboardSummaryQueryHandler(
        IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _user = user;
        _facility = facility;
        _clock = clock;
    }

    private bool Has(params string[] roles) => roles.Any(_user.IsInRole);

    public async Task<DashboardSummaryDto> Handle(GetDashboardSummaryQuery request, CancellationToken ct)
    {
        var (todayStart, todayEnd) = _clock.TodayUtcRange();
        var fid = _facility.ActiveFacilityId;

        var admin = Has(SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager);
        var finance = admin || Has(SystemRoles.Finance, SystemRoles.Reception);
        var pharmacy = admin || Has(SystemRoles.Pharmacist);
        var doctor = Has(SystemRoles.Doctor);

        var appointments = _db.Appointments.AsNoTracking();
        var visits = _db.Visits.AsNoTracking();
        var labOrders = _db.LaboratoryOrders.AsNoTracking();
        var invoices = _db.Invoices.AsNoTracking();
        var payments = _db.Payments.AsNoTracking();
        if (fid is int f)
        {
            appointments = appointments.Where(x => x.FacilityId == f);
            visits = visits.Where(x => x.FacilityId == f);
            labOrders = labOrders.Where(x => x.FacilityId == f);
            invoices = invoices.Where(x => x.FacilityId == f);
            payments = payments.Where(x => x.FacilityId == f);
        }

        // Appointment times are entered and stored as clinic-local wall-clock times.
        var localDayStart = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).Date;
        var localDayEnd = localDayStart.AddDays(1);
        var todaysAppointments = appointments.Where(x => x.ScheduledStart >= localDayStart && x.ScheduledStart < localDayEnd);
        var apptByStatus = await todaysAppointments
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var openLab = labOrders.Where(x =>
            x.Status != LaboratoryOrderStatus.Delivered &&
            x.Status != LaboratoryOrderStatus.Cancelled &&
            x.Status != LaboratoryOrderStatus.Validated);

        var admitted = _db.Admissions.AsNoTracking().Where(a => a.Status == Domain.Inpatient.AdmissionStatus.Admitted);
        if (fid is int fa)
            admitted = admitted.Where(a => a.FacilityId == fa);

        var result = new DashboardSummaryDto
        {
            GeneratedAtUtc = _clock.UtcNow,
            PatientsTotal = await _db.Patients.CountAsync(ct),
            NewPatientsToday = await _db.Patients.CountAsync(x => x.CreatedAt >= todayStart && x.CreatedAt < todayEnd, ct),
            AppointmentsToday = apptByStatus.Sum(x => x.Count),
            AppointmentsPendingToday = apptByStatus
                .Where(x => x.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)
                .Sum(x => x.Count),
            AppointmentsCompletedToday = apptByStatus.Where(x => x.Status == AppointmentStatus.Completed).Sum(x => x.Count),
            AppointmentsNoShowToday = apptByStatus.Where(x => x.Status == AppointmentStatus.NoShow).Sum(x => x.Count),
            VisitsToday = await visits.CountAsync(x => x.VisitDate >= todayStart && x.VisitDate < todayEnd, ct),
            LabOrdersOpen = await openLab.CountAsync(ct),
            LabOrdersUrgentOpen = await openLab.CountAsync(x => x.Priority >= LabPriority.High, ct),
            InpatientsCurrent = await admitted.CountAsync(ct),
            InpatientsAtRisk = await admitted.CountAsync(a =>
                _db.VitalSigns
                    .Where(v => v.PatientId == a.PatientId && v.RecordedAt >= a.AdmittedAt)
                    .OrderByDescending(v => v.RecordedAt)
                    .Select(v => v.News2Risk)
                    .FirstOrDefault() >= Domain.Clinical.News2Risk.Medium, ct),
        };

        if (finance)
        {
            var since = todayStart.AddDays(-13);
            var recent = await payments
                .Where(x => x.PaymentDate >= since && x.PaymentDate < todayEnd)
                .Select(x => new { x.PaymentDate, x.Amount, x.Method })
                .ToListAsync(ct);

            var tz = _clock.LocalTimeZone;
            var byDay = recent
                .GroupBy(x => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(x.PaymentDate, DateTimeKind.Utc), tz).Date)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
            var localToday = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, tz).Date;
            var series = Enumerable.Range(0, 14)
                .Select(i => localToday.AddDays(i - 13))
                .Select(d => new DailyAmountDto(d, byDay.GetValueOrDefault(d)))
                .ToList();

            var today = recent.Where(x => x.PaymentDate >= todayStart).ToList();
            var outstanding = invoices.Where(x =>
                x.Status != InvoiceStatus.Paid && x.Status != InvoiceStatus.Cancelled);

            result = Merge(result, new DashboardSummaryDto
            {
                RevenueToday = today.Sum(x => x.Amount),
                RevenueTodayByMethod = today
                    .GroupBy(x => string.IsNullOrWhiteSpace(x.Method) ? "Cash" : x.Method!.Trim())
                    .Select(g => new MethodAmountDto(g.Key, g.Sum(x => x.Amount)))
                    .OrderByDescending(x => x.Amount)
                    .ToList(),
                RevenueLast14Days = series,
                OutstandingInvoices = await outstanding.CountAsync(ct),
                OutstandingAmount = await outstanding.SumAsync(x => (decimal?)(x.TotalAmount - x.PaidAmount), ct) ?? 0m,
                HasOpenCashShift = await _db.CashRegisterSessions.AnyAsync(x =>
                    x.OpenedByUserId == _user.UserId && x.Status == CashRegisterSessionStatus.Open, ct),
            });
        }

        if (pharmacy)
        {
            var in30 = todayStart.AddDays(30);
            result = Merge(result, new DashboardSummaryDto
            {
                BatchesExpiringIn30Days = await _db.StockBatches.ForFacility(fid).CountAsync(x =>
                    x.QuantityOnHand > 0 && x.ExpiryDate >= todayStart && x.ExpiryDate < in30, ct),
                ExpiredBatchesWithStock = await _db.StockBatches.ForFacility(fid).CountAsync(x =>
                    x.QuantityOnHand > 0 && x.ExpiryDate < todayStart, ct),
                PrescriptionsAwaitingDispense = await _db.Prescriptions.CountAsync(x =>
                    x.Status == Domain.Patients.PrescriptionStatus.Issued, ct),
                LowStockProducts = await _db.Products.CountAsync(p =>
                    p.IsActive && p.ReorderLevel != null &&
                    (p.Batches.Where(b => (b.ExpiryDate == null || b.ExpiryDate >= todayStart) && (fid == null || b.FacilityId == null || b.FacilityId == fid))
                        .Sum(b => (int?)b.QuantityOnHand) ?? 0) <= p.ReorderLevel, ct),
            });
        }

        if (doctor && _user.UserId is int uid)
        {
            var staffId = await _db.StaffMembers
                .Where(x => x.UserId == uid)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync(ct);

            if (staffId is int sid)
            {
                var mine = await todaysAppointments
                    .Where(x => x.DoctorId == sid && x.Status != AppointmentStatus.Cancelled)
                    .OrderBy(x => x.ScheduledStart)
                    .Take(25)
                    .Select(x => new DashboardAppointmentDto
                    {
                        Id = x.Id,
                        PatientId = x.PatientId,
                        PatientName = _db.Patients.Where(p => p.Id == x.PatientId).Select(p => p.FullName).FirstOrDefault() ?? "",
                        ScheduledStart = x.ScheduledStart,
                        Status = x.Status,
                        Reason = x.Reason
                    })
                    .ToListAsync(ct);

                result = Merge(result, new DashboardSummaryDto { MyAppointmentsToday = mine });
            }
        }

        return result;
    }

    /// <summary>Copies the role-specific (nullable) sections of <paramref name="extra"/> onto <paramref name="baseDto"/>.</summary>
    private static DashboardSummaryDto Merge(DashboardSummaryDto baseDto, DashboardSummaryDto extra) => new()
    {
        GeneratedAtUtc = baseDto.GeneratedAtUtc,
        PatientsTotal = baseDto.PatientsTotal,
        NewPatientsToday = baseDto.NewPatientsToday,
        AppointmentsToday = baseDto.AppointmentsToday,
        AppointmentsPendingToday = baseDto.AppointmentsPendingToday,
        AppointmentsCompletedToday = baseDto.AppointmentsCompletedToday,
        AppointmentsNoShowToday = baseDto.AppointmentsNoShowToday,
        VisitsToday = baseDto.VisitsToday,
        LabOrdersOpen = baseDto.LabOrdersOpen,
        LabOrdersUrgentOpen = baseDto.LabOrdersUrgentOpen,
        InpatientsCurrent = baseDto.InpatientsCurrent,
        InpatientsAtRisk = baseDto.InpatientsAtRisk,
        RevenueToday = extra.RevenueToday ?? baseDto.RevenueToday,
        OutstandingAmount = extra.OutstandingAmount ?? baseDto.OutstandingAmount,
        OutstandingInvoices = extra.OutstandingInvoices ?? baseDto.OutstandingInvoices,
        RevenueLast14Days = extra.RevenueLast14Days ?? baseDto.RevenueLast14Days,
        RevenueTodayByMethod = extra.RevenueTodayByMethod ?? baseDto.RevenueTodayByMethod,
        BatchesExpiringIn30Days = extra.BatchesExpiringIn30Days ?? baseDto.BatchesExpiringIn30Days,
        ExpiredBatchesWithStock = extra.ExpiredBatchesWithStock ?? baseDto.ExpiredBatchesWithStock,
        PrescriptionsAwaitingDispense = extra.PrescriptionsAwaitingDispense ?? baseDto.PrescriptionsAwaitingDispense,
        LowStockProducts = extra.LowStockProducts ?? baseDto.LowStockProducts,
        MyAppointmentsToday = extra.MyAppointmentsToday ?? baseDto.MyAppointmentsToday,
        HasOpenCashShift = extra.HasOpenCashShift ?? baseDto.HasOpenCashShift,
    };
}
