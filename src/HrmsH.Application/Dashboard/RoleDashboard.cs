using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using static HrmsH.Application.Common.Localization.Tr;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Inpatient;
using HrmsH.Application.Inpatient;
using HrmsH.Domain.Queue;
using MediatR;
using Microsoft.EntityFrameworkCore;
using HrmsH.Application.Pharmacy.Stock;

namespace HrmsH.Application.Dashboard;

// ============================== Generic dashboard payload ==============================
// The frontend renders any role's dashboard from these shapes: KPI tiles, charts and lists.

public sealed class RoleDashboardDto
{
    /// <summary>management | reception | doctor | nurse | finance | pharmacy | laboratory</summary>
    public required string Role { get; init; }
    public required string Title { get; init; }
    public DateTime GeneratedAtUtc { get; init; }
    public List<KpiDto> Kpis { get; } = new();
    public List<ChartDto> Charts { get; } = new();
    public List<ListDto> Lists { get; } = new();
}

public sealed class KpiDto
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public decimal? Value { get; init; }
    /// <summary>number | currency | percent | minutes | hours</summary>
    public string Format { get; init; } = "number";
    /// <summary>Relative change vs the comparison period, in percent (e.g. +12.5).</summary>
    public decimal? DeltaPercent { get; init; }
    public string? DeltaLabel { get; init; }
    /// <summary>True when an increase is bad (e.g. no-show rate), so the delta is coloured accordingly.</summary>
    public bool InverseDelta { get; init; }
    public string? Hint { get; init; }
    /// <summary>neutral | good | warning | critical</summary>
    public string Tone { get; init; } = "neutral";
    public string Icon { get; init; } = "ri-bar-chart-line";
    public string? Route { get; init; }
    /// <summary>Optional small trend (oldest → newest).</summary>
    public List<decimal>? Trend { get; init; }
}

public sealed class ChartDto
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    /// <summary>area | bar | hbar | donut</summary>
    public required string Type { get; init; }
    /// <summary>number | currency | percent | hours</summary>
    public string Format { get; init; } = "number";
    public List<string> Labels { get; init; } = new();
    public List<ChartSeriesDto> Series { get; init; } = new();
    /// <summary>For bars whose categories carry a status meaning (good/warning/critical/neutral per label).</summary>
    public List<string>? Tones { get; init; }
    public string? Route { get; init; }
    /// <summary>Layout hint: 12 = full width, 8, 6 or 4 columns.</summary>
    public int Width { get; init; } = 6;
}

public sealed class ChartSeriesDto
{
    public required string Name { get; init; }
    public List<decimal> Values { get; init; } = new();
}

public sealed class ListDto
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string? Route { get; init; }
    public string? EmptyText { get; init; }
    public List<ListRowDto> Rows { get; init; } = new();
}

public sealed class ListRowDto
{
    public required string Primary { get; init; }
    public string? Secondary { get; init; }
    public string? Meta { get; init; }
    public string? Badge { get; init; }
    /// <summary>neutral | good | warning | critical | info</summary>
    public string BadgeTone { get; init; } = "neutral";
    public string? Route { get; init; }
}

// ============================== Query ==============================

/// <param name="Role">Dashboard to build; must be one the user may see. Null = the user's primary role.</param>
public sealed record GetRoleDashboardQuery(string? Role) : IRequest<RoleDashboardDto>;

public sealed class GetRoleDashboardQueryHandler : IRequestHandler<GetRoleDashboardQuery, RoleDashboardDto>
{
    /// <summary>Dashboard key → roles that may open it (first match is the user's default).</summary>
    public static readonly (string Key, string[] Roles)[] Dashboards =
    [
        ("management", [SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager]),
        ("doctor", [SystemRoles.Doctor]),
        ("nurse", [SystemRoles.Nurse]),
        ("reception", [SystemRoles.Reception]),
        ("finance", [SystemRoles.Finance, SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager]),
        ("pharmacy", [SystemRoles.Pharmacist, SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager]),
        ("laboratory", [SystemRoles.Laboratory, "Laboratori", SystemRoles.SuperAdmin, SystemRoles.HospitalAdmin, SystemRoles.Manager]),
    ];

    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetRoleDashboardQueryHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _user = user;
        _facility = facility;
        _clock = clock;
    }

    public static IReadOnlyList<string> AvailableFor(ICurrentUserService user) =>
        Dashboards.Where(d => d.Roles.Any(user.IsInRole)).Select(d => d.Key).ToList();

    public async Task<RoleDashboardDto> Handle(GetRoleDashboardQuery request, CancellationToken ct)
    {
        var available = AvailableFor(_user);
        if (available.Count == 0)
            throw new ForbiddenAccessException("No dashboard is available for your role.");

        var key = request.Role?.Trim().ToLowerInvariant() ?? available[0];
        if (!available.Contains(key))
            throw new ForbiddenAccessException("You cannot open this dashboard.");

        var ctx = new Ctx(_clock, _facility.ActiveFacilityId);
        return key switch
        {
            "management" => await ManagementAsync(ctx, ct),
            "doctor" => await DoctorAsync(ctx, ct),
            "nurse" => await NurseAsync(ctx, ct),
            "reception" => await ReceptionAsync(ctx, ct),
            "finance" => await FinanceAsync(ctx, ct),
            "pharmacy" => await PharmacyAsync(ctx, ct),
            "laboratory" => await LaboratoryAsync(ctx, ct),
            _ => throw new NotFoundException("Unknown dashboard.")
        };
    }

    // ---------------------------------------------------------------- time helpers

    private sealed class Ctx
    {
        public Ctx(IDateTime clock, int? facilityId)
        {
            Tz = clock.LocalTimeZone;
            NowUtc = clock.UtcNow;
            Today = TimeZoneInfo.ConvertTimeFromUtc(NowUtc, Tz).Date;
            FacilityId = facilityId;
        }

        public TimeZoneInfo Tz { get; }
        public DateTime NowUtc { get; }
        /// <summary>Clinic-local calendar date.</summary>
        public DateTime Today { get; }
        public int? FacilityId { get; }

        public DateTime UtcStartOf(DateTime localDate) =>
            TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDate.Date, DateTimeKind.Unspecified), Tz);

        public DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Tz);

        public DateTime MonthStart => new(Today.Year, Today.Month, 1);
    }

    private static List<string> DayLabels(DateTime firstDay, int days) =>
        Enumerable.Range(0, days).Select(i => firstDay.AddDays(i).ToString("dd.MM")).ToList();

    /// <summary>Sums values into one bucket per local day from <paramref name="firstDay"/>.</summary>
    private static List<decimal> DayBuckets(IEnumerable<(DateTime LocalDate, decimal Value)> points, DateTime firstDay, int days)
    {
        var buckets = new decimal[days];
        foreach (var (date, value) in points)
        {
            var i = (date.Date - firstDay).Days;
            if (i >= 0 && i < days)
                buckets[i] += value;
        }
        return buckets.ToList();
    }

    private static decimal? Change(decimal current, decimal previous) =>
        previous == 0 ? null : Math.Round((current - previous) / previous * 100m, 1);

    private static string Short(string? text, int max = 40)
    {
        if (string.IsNullOrWhiteSpace(text)) return "—";
        var t = text.Trim();
        return t.Length <= max ? t : t[..(max - 1)] + "…";
    }

    // ---------------------------------------------------------------- scoped sets

    private IQueryable<Domain.Billing.Payment> Payments(Ctx c) =>
        c.FacilityId is int f ? _db.Payments.Where(p => p.FacilityId == f) : _db.Payments;
    private IQueryable<Domain.Patients.Visit> Visits(Ctx c) =>
        c.FacilityId is int f ? _db.Visits.Where(v => v.FacilityId == f) : _db.Visits;
    private IQueryable<Appointment> Appointments(Ctx c) =>
        c.FacilityId is int f ? _db.Appointments.Where(a => a.FacilityId == f) : _db.Appointments;
    private IQueryable<Invoice> Invoices(Ctx c) =>
        c.FacilityId is int f ? _db.Invoices.Where(i => i.FacilityId == f) : _db.Invoices;
    private IQueryable<LaboratoryOrder> LabOrders(Ctx c) =>
        c.FacilityId is int f ? _db.LaboratoryOrders.Where(o => o.FacilityId == f) : _db.LaboratoryOrders;
    private IQueryable<QueueTicket> TodayQueue(Ctx c) =>
        c.FacilityId is int f ? _db.QueueTickets.Where(t => t.ServiceDate == c.Today && t.FacilityId == f) : _db.QueueTickets.Where(t => t.ServiceDate == c.Today);
    private IQueryable<Admission> CurrentAdmissions(Ctx c) =>
        (c.FacilityId is int f ? _db.Admissions.Where(a => a.FacilityId == f) : _db.Admissions)
            .Where(a => a.Status == AdmissionStatus.Admitted);

    private async Task<(List<decimal> Series, decimal Total)> RevenueDailyAsync(Ctx c, int days, CancellationToken ct)
    {
        var first = c.Today.AddDays(-(days - 1));
        var since = c.UtcStartOf(first);
        var rows = await Payments(c).AsNoTracking()
            .Where(p => p.PaymentDate >= since)
            .Select(p => new { p.PaymentDate, p.Amount })
            .ToListAsync(ct);
        var series = DayBuckets(rows.Select(r => (c.Local(r.PaymentDate), r.Amount)), first, days);
        return (series, series.Sum());
    }

    private async Task<ChartDto> RevenueByMethodAsync(Ctx c, int days, CancellationToken ct)
    {
        var since = c.UtcStartOf(c.Today.AddDays(-(days - 1)));
        var rows = await Payments(c).AsNoTracking()
            .Where(p => p.PaymentDate >= since)
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);
        var merged = rows
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Method) ? "Cash" : r.Method!.Trim())
            .Select(g => (Label: T(g.Key), Value: g.Sum(x => x.Amount)))
            .OrderByDescending(x => x.Value)
            .ToList();
        return Donut("revenueByMethod", T("Revenue by payment method"), F("Last {0} days", days), merged, "currency", 4, "/billing");
    }

    private static ChartDto Donut(string key, string title, string? subtitle, List<(string Label, decimal Value)> slices,
        string format = "number", int width = 4, string? route = null, List<string>? tones = null)
    {
        // Keep at most 5 slices; the rest fold into "Other" so colours never cycle.
        var top = slices.Where(s => s.Value > 0).Take(5).ToList();
        var rest = slices.Where(s => s.Value > 0).Skip(5).Sum(s => s.Value);
        if (rest > 0) top.Add((T("Other"), rest));
        return new ChartDto
        {
            Key = key, Title = title, Subtitle = subtitle, Type = "donut", Format = format, Width = width, Route = route,
            Labels = top.Select(s => s.Label).ToList(),
            Series = [new ChartSeriesDto { Name = title, Values = top.Select(s => s.Value).ToList() }],
            Tones = tones
        };
    }

    private static ChartDto HBar(string key, string title, string? subtitle, List<(string Label, decimal Value)> rows,
        string seriesName, string format = "number", int width = 6, string? route = null) => new()
    {
        Key = key, Title = title, Subtitle = subtitle, Type = "hbar", Format = format, Width = width, Route = route,
        Labels = rows.Select(r => r.Label).ToList(),
        Series = [new ChartSeriesDto { Name = seriesName, Values = rows.Select(r => r.Value).ToList() }]
    };

    // ================================================================ MANAGEMENT

    private async Task<RoleDashboardDto> ManagementAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "management", Title = T("Hospital overview"), GeneratedAtUtc = c.NowUtc };

        // Month-to-date vs the same number of days last month.
        var monthStartUtc = c.UtcStartOf(c.MonthStart);
        var prevStart = c.MonthStart.AddMonths(-1);
        var prevStartUtc = c.UtcStartOf(prevStart);
        var prevEndUtc = c.UtcStartOf(prevStart.AddDays((c.Today - c.MonthStart).Days + 1));

        var revenueMtd = await Payments(c).Where(p => p.PaymentDate >= monthStartUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var revenuePrev = await Payments(c).Where(p => p.PaymentDate >= prevStartUtc && p.PaymentDate < prevEndUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var visitsMtd = await Visits(c).CountAsync(v => v.VisitDate >= monthStartUtc, ct);
        var visitsPrev = await Visits(c).CountAsync(v => v.VisitDate >= prevStartUtc && v.VisitDate < prevEndUtc, ct);
        var newPatientsMtd = await _db.Patients.CountAsync(p => p.CreatedAt >= monthStartUtc, ct);
        var newPatientsPrev = await _db.Patients.CountAsync(p => p.CreatedAt >= prevStartUtc && p.CreatedAt < prevEndUtc, ct);

        var since30Local = c.Today.AddDays(-29);
        var appt30 = await Appointments(c).AsNoTracking()
            .Where(a => a.ScheduledStart >= since30Local && a.ScheduledStart < c.Today.AddDays(1))
            .GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var finished = appt30.Where(x => x.Key is AppointmentStatus.Completed or AppointmentStatus.NoShow).Sum(x => x.Count);
        var noShowRate = finished == 0 ? (decimal?)null : Math.Round(100m * appt30.Where(x => x.Key == AppointmentStatus.NoShow).Sum(x => x.Count) / finished, 1);

        var beds = await (c.FacilityId is int f ? _db.Beds.Where(b => b.Ward.FacilityId == f) : _db.Beds)
            .Where(b => b.IsActive && b.Ward.IsActive)
            .GroupBy(b => b.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var inService = beds.Where(b => b.Key != BedStatus.OutOfService).Sum(b => b.Count);
        var occupancy = inService == 0 ? (decimal?)null : Math.Round(100m * beds.Where(b => b.Key == BedStatus.Occupied).Sum(b => b.Count) / inService, 0);

        var (revenue30, revenue30Total) = await RevenueDailyAsync(c, 30, ct);

        d.Kpis.Add(new KpiDto { Key = "revenueMtd", Label = T("Revenue this month"), Value = revenueMtd, Format = "currency",
            DeltaPercent = Change(revenueMtd, revenuePrev), DeltaLabel = T("vs same days last month"), Icon = "ri-money-euro-circle-line",
            Route = "/billing", Trend = revenue30.TakeLast(14).ToList() });
        d.Kpis.Add(new KpiDto { Key = "visitsMtd", Label = T("Visits this month"), Value = visitsMtd,
            DeltaPercent = Change(visitsMtd, visitsPrev), DeltaLabel = T("vs same days last month"), Icon = "ri-stethoscope-line", Route = "/visits" });
        d.Kpis.Add(new KpiDto { Key = "newPatients", Label = T("New patients this month"), Value = newPatientsMtd,
            DeltaPercent = Change(newPatientsMtd, newPatientsPrev), DeltaLabel = T("vs same days last month"), Icon = "ri-user-add-line", Route = "/patients" });
        d.Kpis.Add(new KpiDto { Key = "noShow", Label = T("No-show rate (30 days)"), Value = noShowRate, Format = "percent",
            Tone = noShowRate >= 15 ? "warning" : "neutral", InverseDelta = true, Icon = "ri-user-unfollow-line", Route = "/appointments" });
        if (occupancy is not null)
            d.Kpis.Add(new KpiDto { Key = "occupancy", Label = T("Bed occupancy"), Value = occupancy, Format = "percent",
                Tone = occupancy >= 90 ? "critical" : occupancy >= 80 ? "warning" : "neutral", Icon = "ri-hotel-bed-line", Route = "/inpatient" });

        d.Charts.Add(new ChartDto { Key = "revenue30", Title = T("Revenue"), Subtitle = F("Last 30 days · total {0} €", revenue30Total.ToString("N2", TextCulture)),
            Type = "area", Format = "currency", Width = 8, Route = "/billing",
            Labels = DayLabels(since30Local, 30), Series = [new ChartSeriesDto { Name = T("Revenue"), Values = revenue30 }] });

        d.Charts.Add(Donut("appointmentOutcomes", T("Appointment outcomes"), T("Last 30 days"),
            appt30.OrderBy(x => x.Key).Select(x => (T(x.Key), (decimal)x.Count)).ToList(), width: 4, route: "/appointments"));

        var visits30 = await Visits(c).AsNoTracking()
            .Where(v => v.VisitDate >= c.UtcStartOf(since30Local))
            .Select(v => new { v.VisitDate, v.DoctorId })
            .ToListAsync(ct);
        d.Charts.Add(new ChartDto { Key = "visits30", Title = T("Visits per day"), Subtitle = T("Last 30 days"), Type = "bar", Width = 8, Route = "/visits",
            Labels = DayLabels(since30Local, 30),
            Series = [new ChartSeriesDto { Name = T("Visits"), Values = DayBuckets(visits30.Select(v => (c.Local(v.VisitDate), 1m)), since30Local, 30) }] });

        d.Charts.Add(await RevenueByMethodAsync(c, 30, ct));

        // Visits by department (through the visiting doctor) and top doctors.
        var doctorIds = visits30.Where(v => v.DoctorId != null).Select(v => v.DoctorId!.Value).Distinct().ToList();
        var doctors = await _db.StaffMembers.AsNoTracking().Where(s => doctorIds.Contains(s.Id))
            .Select(s => new { s.Id, s.FullName, s.DepartmentId }).ToListAsync(ct);
        var deptIds = doctors.Where(x => x.DepartmentId != null).Select(x => x.DepartmentId!.Value).Distinct().ToList();
        var depts = await _db.Departments.AsNoTracking().Where(x => deptIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var doctorById = doctors.ToDictionary(x => x.Id);

        var byDept = visits30
            .GroupBy(v => v.DoctorId is int id && doctorById.TryGetValue(id, out var doc) && doc.DepartmentId is int dep && depts.TryGetValue(dep, out var n) ? n : T("Unassigned"))
            .Select(g => (g.Key, (decimal)g.Count())).OrderByDescending(x => x.Item2).Take(8).ToList();
        d.Charts.Add(HBar("visitsByDept", T("Visits by department"), T("Last 30 days"), byDept, T("Visits"), width: 6));

        var byDoctor = visits30.Where(v => v.DoctorId != null)
            .GroupBy(v => doctorById.TryGetValue(v.DoctorId!.Value, out var doc) ? doc.FullName : T("Unknown"))
            .Select(g => (g.Key, (decimal)g.Count())).OrderByDescending(x => x.Item2).Take(8).ToList();
        d.Charts.Add(HBar("topDoctors", T("Most active doctors"), T("Visits, last 30 days"), byDoctor, T("Visits"), width: 6, route: "/doctors"));

        return d;
    }

    // ================================================================ DOCTOR

    private async Task<RoleDashboardDto> DoctorAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "doctor", Title = T("My day"), GeneratedAtUtc = c.NowUtc };

        var staff = await _db.StaffMembers.AsNoTracking()
            .Where(s => s.UserId == _user.UserId)
            .Select(s => new { s.Id, s.DepartmentId })
            .FirstOrDefaultAsync(ct);
        if (staff is null)
        {
            d.Lists.Add(new ListDto { Key = "setup", Title = T("Profile not linked"), EmptyText = T("Your user is not linked to a doctor profile. Ask an administrator to link it.") });
            return d;
        }

        var me = staff.Id;
        var todayAppointments = await Appointments(c).AsNoTracking()
            .Where(a => a.DoctorId == me && a.ScheduledStart >= c.Today && a.ScheduledStart < c.Today.AddDays(1) && a.Status != AppointmentStatus.Cancelled)
            .OrderBy(a => a.ScheduledStart)
            .Select(a => new { a.Id, a.PatientId, a.ScheduledStart, a.Status, a.Reason, FullName = _db.Patients.Where(px => px.Id == a.PatientId).Select(px => px.FullName).FirstOrDefault() ?? "" })
            .ToListAsync(ct);

        var monthStartUtc = c.UtcStartOf(c.MonthStart);
        var visitsMtd = await Visits(c).CountAsync(v => v.DoctorId == me && v.VisitDate >= monthStartUtc, ct);
        var shareMtd = await _db.DoctorRevenueShares.Where(s => s.DoctorId == me && s.Date >= c.MonthStart).SumAsync(s => (decimal?)s.DoctorAmount, ct) ?? 0;
        var waiting = await TodayQueue(c).CountAsync(t => t.Status == QueueTicketStatus.Waiting &&
            (t.DoctorId == me || (t.DoctorId == null && t.DepartmentId == staff.DepartmentId)), ct);
        var myInpatients = await CurrentAdmissions(c).CountAsync(a => a.AttendingDoctorId == me, ct);

        d.Kpis.Add(new KpiDto { Key = "apptToday", Label = T("My appointments today"), Value = todayAppointments.Count,
            Hint = F("{0} done", todayAppointments.Count(a => a.Status == AppointmentStatus.Completed)), Icon = "ri-calendar-check-line", Route = "/appointments" });
        d.Kpis.Add(new KpiDto { Key = "waiting", Label = T("Waiting for me"), Value = waiting, Tone = waiting >= 5 ? "warning" : "neutral",
            Icon = "ri-team-line", Route = "/queue" });
        d.Kpis.Add(new KpiDto { Key = "visitsMtd", Label = T("My visits this month"), Value = visitsMtd, Icon = "ri-stethoscope-line", Route = "/visits" });
        d.Kpis.Add(new KpiDto { Key = "inpatients", Label = T("My inpatients"), Value = myInpatients, Icon = "ri-hotel-bed-line", Route = "/inpatient" });
        d.Kpis.Add(new KpiDto { Key = "share", Label = T("My revenue share (month)"), Value = shareMtd, Format = "currency", Icon = "ri-wallet-3-line", Route = "/reports/doctor-revenue" });

        var since30 = c.Today.AddDays(-29);
        var myVisits = await Visits(c).AsNoTracking()
            .Where(v => v.DoctorId == me && v.VisitDate >= c.UtcStartOf(since30))
            .Select(v => new { v.VisitDate, v.Diagnosis })
            .ToListAsync(ct);
        d.Charts.Add(new ChartDto { Key = "myVisits", Title = T("My visits per day"), Subtitle = T("Last 30 days"), Type = "bar", Width = 8, Route = "/visits",
            Labels = DayLabels(since30, 30),
            Series = [new ChartSeriesDto { Name = T("Visits"), Values = DayBuckets(myVisits.Select(v => (c.Local(v.VisitDate), 1m)), since30, 30) }] });

        var outcomes = await Appointments(c).AsNoTracking()
            .Where(a => a.DoctorId == me && a.ScheduledStart >= since30 && a.ScheduledStart < c.Today.AddDays(1))
            .GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        d.Charts.Add(Donut("myOutcomes", T("My appointment outcomes"), T("Last 30 days"),
            outcomes.OrderBy(x => x.Key).Select(x => (T(x.Key), (decimal)x.Count)).ToList(), width: 4));

        var since90 = c.UtcStartOf(c.Today.AddDays(-89));
        var diagnoses = await Visits(c).AsNoTracking()
            .Where(v => v.DoctorId == me && v.VisitDate >= since90 && v.Diagnosis != null && v.Diagnosis != "")
            .Select(v => v.Diagnosis!)
            .ToListAsync(ct);
        var topDx = diagnoses.GroupBy(x => x.Trim().ToLowerInvariant())
            .Select(g => (Short(g.First(), 32), (decimal)g.Count()))
            .OrderByDescending(x => x.Item2).Take(6).ToList();
        d.Charts.Add(HBar("topDiagnoses", T("My most frequent diagnoses"), T("Last 90 days"), topDx, T("Visits"), width: 6));

        d.Lists.Add(new ListDto
        {
            Key = "schedule", Title = T("Today's schedule"), Route = "/appointments", EmptyText = T("No appointments booked for today."),
            Rows = todayAppointments.Select(a => new ListRowDto
            {
                Primary = a.FullName, Secondary = a.Reason, Meta = a.ScheduledStart.ToString("HH:mm"),
                Badge = T(a.Status),
                BadgeTone = a.Status switch
                {
                    AppointmentStatus.Completed => "good",
                    AppointmentStatus.NoShow => "critical",
                    AppointmentStatus.Confirmed => "info",
                    _ => "warning"
                },
                Route = $"/patients/{a.PatientId}/card"
            }).ToList()
        });

        return d;
    }

    // ================================================================ NURSE

    private async Task<RoleDashboardDto> NurseAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "nurse", Title = T("Ward & triage"), GeneratedAtUtc = c.NowUtc };

        var inpatients = await CurrentAdmissions(c).AsNoTracking()
            .Select(a => new
            {
                a.PatientId, a.AdmittedAt, FullName = _db.Patients.Where(px => px.Id == a.PatientId).Select(px => px.FullName).FirstOrDefault() ?? "",
                Bed = _db.Beds.Where(b => b.Id == a.BedId).Select(b => b.Ward.Name + " · " + b.Code).FirstOrDefault(),
                Latest = _db.VitalSigns.Where(v => v.PatientId == a.PatientId && v.RecordedAt >= a.AdmittedAt)
                    .OrderByDescending(v => v.RecordedAt)
                    .Select(v => new { v.News2Score, v.News2Risk, v.RecordedAt }).FirstOrDefault()
            })
            .ToListAsync(ct);

        var todayUtc = c.UtcStartOf(c.Today);
        var vitalsToday = await _db.VitalSigns.CountAsync(v => v.RecordedAt >= todayUtc, ct);
        var atRisk = inpatients.Count(i => i.Latest?.News2Risk >= News2Risk.Medium);
        // Observations due: no vitals in the last 8 hours.
        var overdue = inpatients.Count(i => i.Latest is null || i.Latest.RecordedAt < c.NowUtc.AddHours(-8));
        var waiting = await TodayQueue(c).CountAsync(t => t.Status == QueueTicketStatus.Waiting, ct);

        // Medication doses due now / overdue today across current admissions.
        var admissionIds = await CurrentAdmissions(c).Select(a => a.Id).ToListAsync(ct);
        var activeOrders = await _db.MedicationOrders.AsNoTracking()
            .Where(o => admissionIds.Contains(o.AdmissionId) && o.Status == MedicationOrderStatus.Active && !o.IsPrn)
            .ToListAsync(ct);
        var orderIds = activeOrders.Select(o => o.Id).ToList();
        var dayStart = c.UtcStartOf(c.Today);
        var answered = (await _db.MedicationAdministrations.AsNoTracking()
                .Where(x => orderIds.Contains(x.MedicationOrderId) && x.ScheduledFor >= dayStart)
                .Select(x => new { x.MedicationOrderId, x.ScheduledFor })
                .ToListAsync(ct))
            .Select(x => (x.MedicationOrderId, x.ScheduledFor!.Value)).ToHashSet();
        var openSlots = activeOrders
            .SelectMany(o => Inpatient.MarSchedule.SlotsOn(o, c.Today, c.Tz).Select(s => (o.Id, s)))
            .Where(x => !answered.Contains(x))
            .Select(x => Inpatient.MarSchedule.SlotState(x.s, c.NowUtc, null))
            .ToList();
        var dosesDue = openSlots.Count(s => s == "Due");
        var dosesOverdue = openSlots.Count(s => s == "Overdue");

        d.Kpis.Add(new KpiDto { Key = "inpatients", Label = T("Inpatients"), Value = inpatients.Count, Icon = "ri-hotel-bed-line", Route = "/inpatient" });
        d.Kpis.Add(new KpiDto { Key = "meds", Label = T("Medication doses due"), Value = dosesDue + dosesOverdue,
            Hint = dosesOverdue > 0 ? F("{0} overdue", dosesOverdue) : T("none overdue"),
            Tone = dosesOverdue > 0 ? "critical" : dosesDue > 0 ? "warning" : "good", Icon = "ri-capsule-line", Route = "/inpatient" });
        d.Kpis.Add(new KpiDto { Key = "atRisk", Label = T("NEWS2 ≥ 5"), Value = atRisk, Tone = atRisk > 0 ? "critical" : "good",
            Hint = T("Urgent clinical review"), Icon = "ri-alarm-warning-line", Route = "/inpatient" });
        d.Kpis.Add(new KpiDto { Key = "overdue", Label = T("Observations due (> 8 h)"), Value = overdue, Tone = overdue > 0 ? "warning" : "good",
            Icon = "ri-time-line", Route = "/inpatient" });
        d.Kpis.Add(new KpiDto { Key = "vitalsToday", Label = T("Vital signs recorded today"), Value = vitalsToday, Icon = "ri-heart-pulse-line" });
        d.Kpis.Add(new KpiDto { Key = "waiting", Label = T("Waiting room"), Value = waiting, Icon = "ri-team-line", Route = "/queue" });

        var riskSlices = new List<(string, decimal)>
        {
            (T("High (7+)"), inpatients.Count(i => i.Latest?.News2Risk == News2Risk.High)),
            (T("Medium (5–6)"), inpatients.Count(i => i.Latest?.News2Risk == News2Risk.Medium)),
            (T("Low–medium"), inpatients.Count(i => i.Latest?.News2Risk == News2Risk.LowMedium)),
            (T("Low"), inpatients.Count(i => i.Latest?.News2Risk == News2Risk.Low)),
            (T("Not scored"), inpatients.Count(i => i.Latest?.News2Risk is null)),
        };
        d.Charts.Add(Donut("news2Mix", T("Inpatients by NEWS2 risk"), T("Latest observation per patient"), riskSlices, width: 4,
            route: "/inpatient", tones: ["critical", "serious", "warning", "good", "neutral"]));

        var since14 = c.Today.AddDays(-13);
        var vitals14 = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.RecordedAt >= c.UtcStartOf(since14)).Select(v => v.RecordedAt).ToListAsync(ct);
        d.Charts.Add(new ChartDto { Key = "vitals14", Title = T("Observations recorded"), Subtitle = T("Last 14 days"), Type = "bar", Width = 8,
            Labels = DayLabels(since14, 14),
            Series = [new ChartSeriesDto { Name = T("Observations"), Values = DayBuckets(vitals14.Select(v => (c.Local(v), 1m)), since14, 14) }] });

        d.Lists.Add(new ListDto
        {
            Key = "watchlist", Title = T("Patient watch list"), Route = "/inpatient", EmptyText = T("No admitted patients."),
            Rows = inpatients
                .OrderByDescending(i => i.Latest?.News2Score ?? -1)
                .ThenBy(i => i.Latest?.RecordedAt ?? DateTime.MinValue)
                .Take(10)
                .Select(i => new ListRowDto
                {
                    Primary = i.FullName,
                    Secondary = i.Bed,
                    Meta = i.Latest is null ? T("no observations") : F("last obs {0}", c.Local(i.Latest.RecordedAt).ToString("dd.MM HH:mm")),
                    Badge = i.Latest?.News2Score is int s ? $"NEWS2 {s}" : "—",
                    BadgeTone = i.Latest?.News2Risk switch
                    {
                        News2Risk.High => "critical",
                        News2Risk.Medium => "critical",
                        News2Risk.LowMedium => "warning",
                        News2Risk.Low => "good",
                        _ => "neutral"
                    },
                    Route = $"/patients/{i.PatientId}/card?tab=vitals"
                }).ToList()
        });

        return d;
    }

    // ================================================================ RECEPTION

    private async Task<RoleDashboardDto> ReceptionAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "reception", Title = T("Front desk"), GeneratedAtUtc = c.NowUtc };

        var todayAppts = await Appointments(c).AsNoTracking()
            .Where(a => a.ScheduledStart >= c.Today && a.ScheduledStart < c.Today.AddDays(1) && a.Status != AppointmentStatus.Cancelled)
            .Select(a => new
            {
                a.Id, a.PatientId, a.ScheduledStart, a.Status, FullName = _db.Patients.Where(px => px.Id == a.PatientId).Select(px => px.FullName).FirstOrDefault() ?? "",
                Doctor = _db.StaffMembers.Where(s => s.Id == a.DoctorId).Select(s => s.FullName).FirstOrDefault()
            })
            .ToListAsync(ct);
        var queue = await TodayQueue(c).AsNoTracking().GroupBy(t => t.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var todayUtc = c.UtcStartOf(c.Today);
        var newPatients = await _db.Patients.CountAsync(p => p.CreatedAt >= todayUtc, ct);
        var paymentsToday = await Payments(c).Where(p => p.PaymentDate >= todayUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;

        var nowLocal = c.Local(c.NowUtc);
        var notArrived = todayAppts.Count(a => a.Status == AppointmentStatus.Pending && a.ScheduledStart < nowLocal);

        d.Kpis.Add(new KpiDto { Key = "appts", Label = T("Appointments today"), Value = todayAppts.Count,
            Hint = F("{0} completed", todayAppts.Count(a => a.Status == AppointmentStatus.Completed)), Icon = "ri-calendar-event-line", Route = "/appointments" });
        d.Kpis.Add(new KpiDto { Key = "late", Label = T("Late / not arrived"), Value = notArrived, Tone = notArrived > 0 ? "warning" : "good",
            Icon = "ri-time-line", Route = "/appointments" });
        d.Kpis.Add(new KpiDto { Key = "waiting", Label = T("In the waiting room"), Value = queue.Where(q => q.Key == QueueTicketStatus.Waiting).Sum(q => q.Count),
            Icon = "ri-team-line", Route = "/queue" });
        d.Kpis.Add(new KpiDto { Key = "newPatients", Label = T("New patients today"), Value = newPatients, Icon = "ri-user-add-line", Route = "/patients" });
        d.Kpis.Add(new KpiDto { Key = "payments", Label = T("Payments taken today"), Value = paymentsToday, Format = "currency", Icon = "ri-money-euro-circle-line", Route = "/cash-register" });

        var hours = Enumerable.Range(7, 13).ToList(); // 07:00–19:00
        d.Charts.Add(new ChartDto { Key = "byHour", Title = T("Appointments by hour"), Subtitle = T("Today"), Type = "bar", Width = 8, Route = "/appointments",
            Labels = hours.Select(h => $"{h:00}:00").ToList(),
            Series = [new ChartSeriesDto { Name = T("Appointments"), Values = hours.Select(h => (decimal)todayAppts.Count(a => a.ScheduledStart.Hour == h)).ToList() }] });

        d.Charts.Add(Donut("queue", T("Waiting room today"), null,
            [
                (T("Waiting"), queue.Where(q => q.Key == QueueTicketStatus.Waiting).Sum(q => q.Count)),
                (T("Called / in service"), queue.Where(q => q.Key is QueueTicketStatus.Called or QueueTicketStatus.InService).Sum(q => q.Count)),
                (T("Completed"), queue.Where(q => q.Key == QueueTicketStatus.Completed).Sum(q => q.Count)),
                (T("No-show / cancelled"), queue.Where(q => q.Key is QueueTicketStatus.NoShow or QueueTicketStatus.Cancelled).Sum(q => q.Count)),
            ], width: 4, route: "/queue"));

        var next7 = await Appointments(c).AsNoTracking()
            .Where(a => a.ScheduledStart >= c.Today && a.ScheduledStart < c.Today.AddDays(7) && a.Status != AppointmentStatus.Cancelled)
            .Select(a => a.ScheduledStart).ToListAsync(ct);
        d.Charts.Add(new ChartDto { Key = "next7", Title = T("Bookings for the next 7 days"), Type = "bar", Width = 6, Route = "/appointments",
            Labels = Enumerable.Range(0, 7).Select(i => c.Today.AddDays(i).ToString("ddd dd.MM", TextCulture)).ToList(),
            Series = [new ChartSeriesDto { Name = T("Appointments"), Values = DayBuckets(next7.Select(s => (s, 1m)), c.Today, 7) }] });

        d.Lists.Add(new ListDto
        {
            Key = "upcoming", Title = T("Expected arrivals"), Route = "/appointments", EmptyText = T("Everyone booked for today has arrived."),
            // Not yet arrived: late patients first (they need a call), then the next ones by time.
            Rows = todayAppts.Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)
                .OrderBy(a => a.ScheduledStart).Take(8)
                .Select(a => new ListRowDto
                {
                    Primary = a.FullName, Secondary = a.Doctor, Meta = a.ScheduledStart.ToString("HH:mm"),
                    Badge = a.ScheduledStart < nowLocal ? T("Late") : T(a.Status),
                    BadgeTone = a.ScheduledStart < nowLocal ? "warning" : "info",
                    Route = $"/patients/{a.PatientId}/card"
                }).ToList()
        });

        return d;
    }

    // ================================================================ FINANCE

    private async Task<RoleDashboardDto> FinanceAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "finance", Title = T("Finance"), GeneratedAtUtc = c.NowUtc };

        var todayUtc = c.UtcStartOf(c.Today);
        var monthStartUtc = c.UtcStartOf(c.MonthStart);
        var prevStart = c.MonthStart.AddMonths(-1);
        var prevEndUtc = c.UtcStartOf(prevStart.AddDays((c.Today - c.MonthStart).Days + 1));

        var today = await Payments(c).Where(p => p.PaymentDate >= todayUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var mtd = await Payments(c).Where(p => p.PaymentDate >= monthStartUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var prev = await Payments(c).Where(p => p.PaymentDate >= c.UtcStartOf(prevStart) && p.PaymentDate < prevEndUtc).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;

        var unpaid = await Invoices(c).AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Cancelled && i.TotalAmount > i.PaidAmount)
            .Select(i => new { i.Id, i.InvoiceNumber, i.InvoiceDate, i.PatientId, Due = i.TotalAmount - i.PaidAmount, FullName = _db.Patients.Where(px => px.Id == i.PatientId).Select(px => px.FullName).FirstOrDefault() ?? "" })
            .ToListAsync(ct);
        var openShifts = await _db.CashRegisterSessions.CountAsync(s => s.Status == CashRegisterSessionStatus.Open, ct);
        var invoicedMtd = await Invoices(c).Where(i => i.InvoiceDate >= monthStartUtc && i.Status != InvoiceStatus.Cancelled).SumAsync(i => (decimal?)i.TotalAmount, ct) ?? 0;
        var collectionRate = invoicedMtd == 0 ? (decimal?)null : Math.Round(100m * Math.Min(mtd, invoicedMtd) / invoicedMtd, 0);

        var (revenue30, total30) = await RevenueDailyAsync(c, 30, ct);

        d.Kpis.Add(new KpiDto { Key = "today", Label = T("Collected today"), Value = today, Format = "currency", Icon = "ri-money-euro-circle-line", Route = "/cash-register" });
        d.Kpis.Add(new KpiDto { Key = "mtd", Label = T("Collected this month"), Value = mtd, Format = "currency",
            DeltaPercent = Change(mtd, prev), DeltaLabel = T("vs same days last month"), Icon = "ri-line-chart-line", Trend = revenue30.TakeLast(14).ToList() });
        d.Kpis.Add(new KpiDto { Key = "outstanding", Label = T("Outstanding balance"), Value = unpaid.Sum(u => u.Due), Format = "currency",
            Hint = F("{0} unpaid invoices", unpaid.Count), Tone = unpaid.Any(u => u.InvoiceDate < c.NowUtc.AddDays(-90)) ? "warning" : "neutral",
            Icon = "ri-error-warning-line", Route = "/billing" });
        d.Kpis.Add(new KpiDto { Key = "collection", Label = T("Collection rate (month)"), Value = collectionRate, Format = "percent",
            Hint = T("Collected ÷ invoiced"), Icon = "ri-percent-line" });
        d.Kpis.Add(new KpiDto { Key = "shifts", Label = T("Open cash shifts"), Value = openShifts, Icon = "ri-safe-2-line", Route = "/cash-register" });

        // Insurance receivables: submitted (claimed) + approved but unpaid.
        var claims = await _db.InsuranceClaims.AsNoTracking()
            .Where(x => x.Status != Domain.Insurance.ClaimStatus.Cancelled && (c.FacilityId == null || x.Invoice.FacilityId == c.FacilityId))
            .Select(x => new
            {
                x.Status, x.ClaimedAmount, x.ApprovedAmount, x.PaidAmount, x.SubmittedAt, x.ClaimNumber, x.InvoiceId,
                Insurer = _db.Insurers.Where(i => i.Id == x.InsurerId).Select(i => new { i.Name, i.PaymentTermsDays }).FirstOrDefault()
            })
            .ToListAsync(ct);
        if (claims.Count > 0)
        {
            decimal Owed(Domain.Insurance.ClaimStatus s, decimal claimed, decimal? approved, decimal paid) => s switch
            {
                Domain.Insurance.ClaimStatus.Submitted => claimed,
                Domain.Insurance.ClaimStatus.Approved or Domain.Insurance.ClaimStatus.PartiallyApproved => (approved ?? 0) - paid,
                _ => 0
            };
            var overdue = claims.Where(x => x.SubmittedAt != null && x.Insurer != null &&
                                            Owed(x.Status, x.ClaimedAmount, x.ApprovedAmount, x.PaidAmount) > 0 &&
                                            x.SubmittedAt.Value.AddDays(x.Insurer.PaymentTermsDays) < c.NowUtc).ToList();
            d.Kpis.Add(new KpiDto { Key = "insurance", Label = T("Owed by insurers"),
                Value = claims.Sum(x => Owed(x.Status, x.ClaimedAmount, x.ApprovedAmount, x.PaidAmount)), Format = "currency",
                Hint = overdue.Count > 0 ? F("{0} claims overdue", overdue.Count) : F("{0} drafts to submit", claims.Count(x => x.Status == Domain.Insurance.ClaimStatus.Draft)),
                Tone = overdue.Count > 0 ? "warning" : "neutral", Icon = "ri-shield-cross-line", Route = "/insurance" });

            var order = new[]
            {
                Domain.Insurance.ClaimStatus.Draft, Domain.Insurance.ClaimStatus.Submitted, Domain.Insurance.ClaimStatus.Approved,
                Domain.Insurance.ClaimStatus.PartiallyApproved, Domain.Insurance.ClaimStatus.Paid, Domain.Insurance.ClaimStatus.Rejected
            };
            d.Charts.Add(Donut("claims", T("Insurance claims"), T("Claimed amount by status"),
                order.Select(s => (T(s),
                    claims.Where(x => x.Status == s).Sum(x => x.ClaimedAmount))).ToList(),
                "currency", 4, "/insurance"));
        }

        d.Charts.Add(new ChartDto { Key = "revenue30", Title = T("Collections"), Subtitle = F("Last 30 days · total {0} €", total30.ToString("N2", TextCulture)),
            Type = "area", Format = "currency", Width = 8, Labels = DayLabels(c.Today.AddDays(-29), 30),
            Series = [new ChartSeriesDto { Name = T("Collected"), Values = revenue30 }] });
        d.Charts.Add(await RevenueByMethodAsync(c, 30, ct));

        decimal Bucket(int from, int? to) => unpaid
            .Where(u => (c.NowUtc - u.InvoiceDate).TotalDays >= from && (to is null || (c.NowUtc - u.InvoiceDate).TotalDays < to))
            .Sum(u => u.Due);
        d.Charts.Add(new ChartDto { Key = "aging", Title = T("Outstanding by age"), Subtitle = T("Unpaid balance by invoice age"), Type = "bar",
            Format = "currency", Width = 6, Route = "/billing",
            Labels = [T("0–30 days"), T("31–60 days"), T("61–90 days"), T("90+ days")],
            Series = [new ChartSeriesDto { Name = T("Outstanding"), Values = [Bucket(0, 31), Bucket(31, 61), Bucket(61, 91), Bucket(91, null)] }],
            Tones = ["good", "warning", "serious", "critical"] });

        var shifts = await _db.CashRegisterSessions.AsNoTracking()
            .Where(s => s.Status == CashRegisterSessionStatus.Closed && s.Difference != null)
            .OrderByDescending(s => s.ClosedAt).Take(10)
            .Select(s => new { s.ClosedAt, s.OpenedByName, s.Difference })
            .ToListAsync(ct);
        shifts.Reverse();
        d.Charts.Add(new ChartDto { Key = "cashDiff", Title = T("Cash differences"), Subtitle = T("Last 10 closed shifts (negative = short)"), Type = "bar",
            Format = "currency", Width = 6, Route = "/cash-register",
            Labels = shifts.Select(s => s.ClosedAt is DateTime x ? c.Local(x).ToString("dd.MM") : "—").ToList(),
            Series = [new ChartSeriesDto { Name = T("Difference"), Values = shifts.Select(s => s.Difference ?? 0).ToList() }],
            Tones = shifts.Select(s => Math.Abs(s.Difference ?? 0) < 0.005m ? "good" : (s.Difference < 0 ? "critical" : "warning")).ToList() });

        // Insurance claims chart goes after the cash charts.
        var claimsChart = d.Charts.FirstOrDefault(x => x.Key == "claims");
        if (claimsChart is not null)
        {
            d.Charts.Remove(claimsChart);
            d.Charts.Add(claimsChart);
        }

        d.Lists.Add(new ListDto
        {
            Key = "largestUnpaid", Title = T("Largest unpaid invoices"), Route = "/billing", EmptyText = T("No unpaid invoices."),
            Rows = unpaid.OrderByDescending(u => u.Due).Take(8).Select(u => new ListRowDto
            {
                Primary = u.FullName, Secondary = u.InvoiceNumber, Meta = F("{0} days", (int)(c.NowUtc - u.InvoiceDate).TotalDays),
                Badge = u.Due.ToString("N2", TextCulture) + " €", BadgeTone = (c.NowUtc - u.InvoiceDate).TotalDays > 90 ? "critical" : "warning",
                Route = $"/patients/{u.PatientId}/billing"
            }).ToList()
        });

        return d;
    }

    // ================================================================ PHARMACY

    private async Task<RoleDashboardDto> PharmacyAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "pharmacy", Title = T("Pharmacy"), GeneratedAtUtc = c.NowUtc };

        var since30 = c.Today.AddDays(-29);
        var since30Utc = c.UtcStartOf(since30);
        var sales = await _db.InvoiceItems.AsNoTracking()
            .Where(i => i.ProductId != null && i.Invoice.InvoiceDate >= since30Utc && i.Invoice.Status != InvoiceStatus.Cancelled &&
                        (c.FacilityId == null || i.Invoice.FacilityId == c.FacilityId))
            .Select(i => new { i.Invoice.InvoiceDate, i.LineTotal, i.Quantity, i.Description, Margin = i.LineTotal - (i.LineCost ?? 0) })
            .ToListAsync(ct);

        var todayUtc = c.UtcStartOf(c.Today);
        var awaiting = await _db.Prescriptions.CountAsync(p => p.Status == Domain.Patients.PrescriptionStatus.Issued, ct);
        var today = c.NowUtc.Date;
        var fid = c.FacilityId;
        var lowStock = await _db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.ReorderLevel != null)
            .Select(p => new { p.Id, p.Name, p.ReorderLevel, OnHand = p.Batches.Where(b => (b.ExpiryDate == null || b.ExpiryDate >= today) && (fid == null || b.FacilityId == null || b.FacilityId == fid)).Sum(b => (int?)b.QuantityOnHand) ?? 0 })
            .Where(p => p.OnHand <= p.ReorderLevel)
            .OrderBy(p => p.OnHand)
            .ToListAsync(ct);
        var expiring = await _db.StockBatches.AsNoTracking().ForFacility(fid)
            .Where(b => b.QuantityOnHand > 0 && b.ExpiryDate != null && b.ExpiryDate < today.AddDays(60))
            .OrderBy(b => b.ExpiryDate)
            .Select(b => new { b.Product.Name, b.BatchNumber, b.ExpiryDate, b.QuantityOnHand })
            .Take(10)
            .ToListAsync(ct);

        d.Kpis.Add(new KpiDto { Key = "salesToday", Label = T("Sales today"), Value = sales.Where(s => s.InvoiceDate >= todayUtc).Sum(s => s.LineTotal),
            Format = "currency", Icon = "ri-shopping-cart-2-line", Route = "/pharmacy/sales" });
        d.Kpis.Add(new KpiDto { Key = "margin", Label = T("Gross margin (30 days)"), Value = sales.Sum(s => s.Margin), Format = "currency",
            Hint = sales.Sum(s => s.LineTotal) == 0 ? null : F("{0}% of sales", Math.Round(100 * sales.Sum(s => s.Margin) / sales.Sum(s => s.LineTotal), 0)),
            Icon = "ri-funds-line" });
        d.Kpis.Add(new KpiDto { Key = "awaiting", Label = T("Prescriptions to dispense"), Value = awaiting, Tone = awaiting > 0 ? "warning" : "good",
            Icon = "ri-capsule-line", Route = "/prescriptions" });
        d.Kpis.Add(new KpiDto { Key = "lowStock", Label = T("Below reorder level"), Value = lowStock.Count, Tone = lowStock.Count > 0 ? "critical" : "good",
            Icon = "ri-arrow-down-circle-line", Route = "/pharmacy/products" });
        var openOrders = await _db.PurchaseOrders.AsNoTracking()
            .Where(o => (c.FacilityId == null || o.FacilityId == c.FacilityId) &&
                        (o.Status == Domain.Pharmacy.PurchaseOrderStatus.Ordered || o.Status == Domain.Pharmacy.PurchaseOrderStatus.PartiallyReceived))
            .Select(o => new { o.ExpectedAt })
            .ToListAsync(ct);
        var lateOrders = openOrders.Count(o => o.ExpectedAt is DateTime e && e.Date < c.Today);
        d.Kpis.Add(new KpiDto { Key = "orders", Label = T("Orders awaiting delivery"), Value = openOrders.Count,
            Hint = lateOrders > 0 ? F("{0} late", lateOrders) : null, Tone = lateOrders > 0 ? "warning" : "neutral",
            Icon = "ri-truck-line", Route = "/pharmacy/orders" });

        d.Kpis.Add(new KpiDto { Key = "expired", Label = T("Expired batches in stock"),
            Value = expiring.Count(e => e.ExpiryDate < today), Tone = expiring.Any(e => e.ExpiryDate < today) ? "critical" : "good",
            Icon = "ri-error-warning-line", Route = "/pharmacy/stock" });

        d.Charts.Add(new ChartDto { Key = "sales30", Title = T("Pharmacy sales"), Subtitle = T("Last 30 days"), Type = "area", Format = "currency", Width = 8,
            Route = "/pharmacy/sales", Labels = DayLabels(since30, 30),
            Series = [new ChartSeriesDto { Name = T("Sales"), Values = DayBuckets(sales.Select(s => (c.Local(s.InvoiceDate), s.LineTotal)), since30, 30) }] });

        var topProducts = sales.GroupBy(s => s.Description)
            .Select(g => (Short(g.Key, 28), g.Sum(x => x.Quantity)))
            .OrderByDescending(x => x.Item2).Take(8).ToList();
        d.Charts.Add(HBar("topProducts", T("Best-selling products"), T("Units, last 30 days"), topProducts, T("Units"), width: 4, route: "/pharmacy/products"));

        d.Lists.Add(new ListDto
        {
            Key = "reorder", Title = T("Reorder now"), Route = "/pharmacy/products", EmptyText = T("All products are above their reorder level."),
            Rows = lowStock.Take(8).Select(p => new ListRowDto
            {
                Primary = p.Name, Meta = F("min {0}", p.ReorderLevel),
                Badge = F("{0} left", p.OnHand), BadgeTone = p.OnHand == 0 ? "critical" : "warning", Route = "/pharmacy/orders"
            }).ToList()
        });
        d.Lists.Add(new ListDto
        {
            Key = "expiring", Title = T("Expiring within 60 days"), Route = "/pharmacy/stock", EmptyText = T("No batches expiring soon."),
            Rows = expiring.Select(e => new ListRowDto
            {
                Primary = e.Name, Secondary = e.BatchNumber is null ? null : F("Batch {0}", e.BatchNumber), Meta = F("{0} units", e.QuantityOnHand),
                Badge = e.ExpiryDate!.Value.ToString("dd.MM.yyyy"), BadgeTone = e.ExpiryDate < today ? "critical" : "warning"
            }).ToList()
        });

        return d;
    }

    // ================================================================ LABORATORY

    private async Task<RoleDashboardDto> LaboratoryAsync(Ctx c, CancellationToken ct)
    {
        var d = new RoleDashboardDto { Role = "laboratory", Title = T("Laboratory"), GeneratedAtUtc = c.NowUtc };

        var open = LabOrders(c).Where(o => o.Status != LaboratoryOrderStatus.Delivered && o.Status != LaboratoryOrderStatus.Cancelled);
        var pipeline = await open.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var urgent = await open.AsNoTracking()
            .Where(o => o.Priority >= LabPriority.High && o.Status != LaboratoryOrderStatus.Validated)
            .OrderByDescending(o => o.Priority).ThenBy(o => o.OrderedAt)
            .Select(o => new { o.Id, o.PatientId, o.OrderedAt, o.Priority, o.Status, FullName = _db.Patients.Where(px => px.Id == o.PatientId).Select(px => px.FullName).FirstOrDefault() ?? "", Tests = o.Items.Count })
            .Take(8).ToListAsync(ct);

        var since30Utc = c.UtcStartOf(c.Today.AddDays(-29));
        var validated = await LabOrders(c).AsNoTracking()
            .Where(o => o.ValidatedAt != null && o.ValidatedAt >= since30Utc)
            .Select(o => new { o.OrderedAt, ValidatedAt = o.ValidatedAt!.Value })
            .ToListAsync(ct);
        var tat = validated.Count == 0 ? (decimal?)null : Math.Round((decimal)validated.Average(v => (v.ValidatedAt - v.OrderedAt).TotalHours), 1);
        var todayUtc = c.UtcStartOf(c.Today);
        var validatedToday = validated.Count(v => v.ValidatedAt >= todayUtc);
        var critical = await _db.LaboratoryResults.CountAsync(r => r.Flag == LaboratoryResultFlag.Critical && r.EnteredAt >= todayUtc, ct);

        d.Kpis.Add(new KpiDto { Key = "open", Label = T("Open orders"), Value = pipeline.Sum(p => p.Count), Icon = "ri-test-tube-line", Route = "/diagnostics/laboratory-orders" });
        d.Kpis.Add(new KpiDto { Key = "urgent", Label = T("Urgent / high priority"), Value = urgent.Count, Tone = urgent.Count > 0 ? "warning" : "good",
            Icon = "ri-flashlight-line", Route = "/diagnostics/laboratory-workflow" });
        d.Kpis.Add(new KpiDto { Key = "validatedToday", Label = T("Validated today"), Value = validatedToday, Icon = "ri-checkbox-circle-line" });
        d.Kpis.Add(new KpiDto { Key = "tat", Label = T("Avg turnaround (30 days)"), Value = tat, Format = "hours", InverseDelta = true,
            Hint = T("Order → validation"), Icon = "ri-timer-line" });
        d.Kpis.Add(new KpiDto { Key = "critical", Label = T("Critical results today"), Value = critical, Tone = critical > 0 ? "critical" : "good",
            Hint = T("Notify the requesting doctor"), Icon = "ri-alarm-warning-line" });

        var stages = new[]
        {
            LaboratoryOrderStatus.Ordered, LaboratoryOrderStatus.Paid, LaboratoryOrderStatus.SampleCollected,
            LaboratoryOrderStatus.InProcess, LaboratoryOrderStatus.Completed, LaboratoryOrderStatus.Validated, LaboratoryOrderStatus.ReTest
        };
        d.Charts.Add(new ChartDto { Key = "pipeline", Title = T("Work in progress"), Subtitle = T("Open orders by stage"), Type = "bar", Width = 6,
            Route = "/diagnostics/laboratory-workflow",
            Labels = stages.Select(s => s == LaboratoryOrderStatus.SampleCollected ? T("Sampled") : s == LaboratoryOrderStatus.InProcess ? T("In process") : T(s)).ToList(),
            Series = [new ChartSeriesDto { Name = T("Orders"), Values = stages.Select(s => (decimal)pipeline.Where(p => p.Key == s).Sum(p => p.Count)).ToList() }] });

        var since14 = c.Today.AddDays(-13);
        var ordered14 = await LabOrders(c).AsNoTracking().Where(o => o.OrderedAt >= c.UtcStartOf(since14)).Select(o => o.OrderedAt).ToListAsync(ct);
        d.Charts.Add(new ChartDto { Key = "orders14", Title = T("Orders received"), Subtitle = T("Last 14 days"), Type = "bar", Width = 6,
            Labels = DayLabels(since14, 14),
            Series = [new ChartSeriesDto { Name = T("Orders"), Values = DayBuckets(ordered14.Select(o => (c.Local(o), 1m)), since14, 14) }] });

        var topTests = await _db.LaboratoryOrderItems.AsNoTracking()
            .Where(i => i.LaboratoryOrder.OrderedAt >= since30Utc && (c.FacilityId == null || i.LaboratoryOrder.FacilityId == c.FacilityId))
            .GroupBy(i => i.DiagnosticTest.Name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).Take(8).ToListAsync(ct);
        d.Charts.Add(HBar("topTests", T("Most requested tests"), T("Last 30 days"), topTests.Select(t => (Short(t.Name, 28), (decimal)t.Count)).ToList(), T("Requests"), width: 6,
            route: "/diagnostics/test-catalog"));

        d.Lists.Add(new ListDto
        {
            Key = "urgent", Title = T("Urgent orders"), Route = "/diagnostics/laboratory-workflow", EmptyText = T("No urgent orders open."),
            Rows = urgent.Select(o => new ListRowDto
            {
                Primary = o.FullName, Secondary = F("Order #{0} · {1} tests · {2}", o.Id, o.Tests, T(o.Status)),
                Meta = c.Local(o.OrderedAt).ToString("dd.MM HH:mm"),
                Badge = T(o.Priority), BadgeTone = o.Priority == LabPriority.Urgent ? "critical" : "warning",
                Route = $"/diagnostics/laboratory-workflow?orderId={o.Id}"
            }).ToList()
        });

        return d;
    }
}
