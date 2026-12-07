using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Diagnostics.Laboratory;

// ───────────────────────────── DTOs (JSON shape unchanged from the old controller) ─────────────────────────────

public sealed class LaboratoryOrderItemDto
{
    public int Id { get; init; }
    public int DiagnosticTestId { get; init; }
    public string TestName { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public string? Notes { get; init; }
}

public sealed class LaboratoryCollectorDto
{
    public int StaffMemberId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public StaffType StaffType { get; init; }
}

public sealed class LaboratorySampleDto
{
    public int Id { get; init; }
    public string SampleType { get; init; } = string.Empty;
    public DateTime CollectedAt { get; init; }
    public int CollectedById { get; init; }
    public string SampleBarcode { get; init; } = string.Empty;
    public DateTime? ReceivedAt { get; init; }
    public string? ReceivedByName { get; init; }
    public DateTime? RejectedAt { get; init; }
    public string? RejectionReason { get; init; }
}

public sealed class LaboratoryResultDto
{
    public int Id { get; init; }
    public int LaboratoryOrderItemId { get; init; }
    public int LaboratorySampleId { get; init; }
    public string Value { get; init; } = string.Empty;
    public string? Unit { get; init; }
    public string? ReferenceRange { get; init; }
    public LaboratoryResultFlag Flag { get; init; }
    public int EnteredById { get; init; }
    public DateTime EnteredAt { get; init; }
}

public sealed class LaboratoryOrderDto
{
    public int Id { get; init; }
    public int PatientId { get; init; }
    public int? VisitId { get; init; }
    public int? ReferringDoctorId { get; init; }
    public DateTime OrderedAt { get; init; }
    public LabPriority Priority { get; init; }
    public string? ClinicalIndication { get; init; }
    public decimal TotalAmount { get; init; }
    public bool IsPaid { get; init; }
    public DateTime? PaidAt { get; init; }
    public string? PaymentMethod { get; init; }
    public LaboratoryOrderStatus Status { get; init; }
    public int? ValidatedById { get; init; }
    public DateTime? ValidatedAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
    public IReadOnlyList<LaboratoryOrderItemDto> Items { get; init; } = [];
    public IReadOnlyList<LaboratorySampleDto> Samples { get; init; } = [];
    public IReadOnlyList<LaboratoryResultDto> Results { get; init; } = [];
}

public sealed class PatientLabHistoryRowDto
{
    public int LaboratoryOrderId { get; init; }
    public DateTime OrderedAt { get; init; }
    public string TestName { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string? Unit { get; init; }
    public string? ReferenceRange { get; init; }
    public LaboratoryResultFlag Flag { get; init; }
    public LaboratoryOrderStatus Status { get; init; }
}

public sealed record LaboratoryOrderPage(IReadOnlyList<LaboratoryOrderDto> Items, int TotalCount);

// ───────────────────────────── shared helpers ─────────────────────────────

internal static class Lab
{
    public static Task<LaboratoryOrder?> LoadAsync(IHrmsDbContext db, int orderId, CancellationToken ct) =>
        db.LaboratoryOrders
            .Include(x => x.Items).ThenInclude(i => i.DiagnosticTest)
            .Include(x => x.Items).ThenInclude(i => i.Results)
            .Include(x => x.Samples)
            .FirstOrDefaultAsync(x => x.Id == orderId, ct);

    public static async Task<LaboratoryOrder> RequireAsync(IHrmsDbContext db, int orderId, CancellationToken ct) =>
        await LoadAsync(db, orderId, ct) ?? throw new NotFoundException("Laboratory order not found.");

    public static async Task<LaboratoryOrder> RequireHeaderAsync(IHrmsDbContext db, int orderId, CancellationToken ct) =>
        await db.LaboratoryOrders.FirstOrDefaultAsync(x => x.Id == orderId, ct)
        ?? throw new NotFoundException("Laboratory order not found.");

    public static bool IsClosed(LaboratoryOrderStatus s) => s is LaboratoryOrderStatus.Cancelled or LaboratoryOrderStatus.Delivered;

    /// <summary>The staff member must exist and be active (ids come from a pick-list in the UI).</summary>
    public static async Task RequireStaffAsync(IHrmsDbContext db, int staffId, string role, CancellationToken ct)
    {
        if (!await db.StaffMembers.AnyAsync(s => s.Id == staffId && s.IsActive, ct))
            throw new InvalidOperationException($"The selected {role} is not an active staff member.");
    }

    public static LaboratoryOrderDto ToDto(LaboratoryOrder x) => new()
    {
        Id = x.Id,
        PatientId = x.PatientId,
        VisitId = x.VisitId,
        ReferringDoctorId = x.ReferringDoctorId,
        OrderedAt = x.OrderedAt,
        Priority = x.Priority,
        ClinicalIndication = x.ClinicalIndication,
        TotalAmount = x.TotalAmount,
        IsPaid = x.IsPaid,
        PaidAt = x.PaidAt,
        PaymentMethod = x.PaymentMethod,
        Status = x.Status,
        ValidatedById = x.ValidatedById,
        ValidatedAt = x.ValidatedAt,
        DeliveredAt = x.DeliveredAt,
        Items = x.Items.OrderBy(i => i.Id).Select(i => new LaboratoryOrderItemDto
        {
            Id = i.Id,
            DiagnosticTestId = i.DiagnosticTestId,
            TestName = i.DiagnosticTest?.Name ?? string.Empty,
            Price = i.Price,
            Notes = i.Notes
        }).ToList(),
        Samples = x.Samples.OrderBy(s => s.Id).Select(ToDto).ToList(),
        Results = x.Items.SelectMany(i => i.Results).OrderBy(r => r.Id).Select(r => new LaboratoryResultDto
        {
            Id = r.Id,
            LaboratoryOrderItemId = r.LaboratoryOrderItemId,
            LaboratorySampleId = r.LaboratorySampleId,
            Value = r.Value,
            Unit = r.Unit,
            ReferenceRange = r.ReferenceRange,
            Flag = r.Flag,
            EnteredById = r.EnteredById,
            EnteredAt = r.EnteredAt
        }).ToList()
    };

    public static LaboratorySampleDto ToDto(LaboratorySample s) => new()
    {
        Id = s.Id,
        SampleType = s.SampleType,
        CollectedAt = s.CollectedAt,
        CollectedById = s.CollectedById,
        SampleBarcode = s.SampleBarcode,
        ReceivedAt = s.ReceivedAt,
        ReceivedByName = s.ReceivedByName,
        RejectedAt = s.RejectedAt,
        RejectionReason = s.RejectionReason
    };
}

/// <summary>
/// Flags a numeric result against its reference range ("3.5-5.1", "3,5 – 5,1", "&lt;200", "&gt;40", "≤ 5").
/// An explicit High/Low/Critical from the technician always wins; "Normal" is corrected when the value is out of range.
/// A value at or beyond the test's critical limits is always Critical, whatever was chosen.
/// </summary>
public static class LabFlagRules
{
    private static readonly Regex Between = new(@"^\s*(-?\d+(?:[.,]\d+)?)\s*[-–—]\s*(-?\d+(?:[.,]\d+)?)\s*$", RegexOptions.Compiled);
    private static readonly Regex Bound = new(@"^\s*(<=|>=|≤|≥|<|>)\s*(-?\d+(?:[.,]\d+)?)\s*$", RegexOptions.Compiled);

    public static LaboratoryResultFlag Resolve(string value, string? referenceRange, LaboratoryResultFlag requested,
        decimal? criticalLow, decimal? criticalHigh)
    {
        if (TryNumber(value, out var v) && ((criticalLow is { } lo && v <= lo) || (criticalHigh is { } hi && v >= hi)))
            return LaboratoryResultFlag.Critical;
        return Resolve(value, referenceRange, requested);
    }

    public static LaboratoryResultFlag Resolve(string value, string? referenceRange, LaboratoryResultFlag requested)
    {
        if (requested != LaboratoryResultFlag.Normal || string.IsNullOrWhiteSpace(referenceRange)) return requested;
        if (!TryNumber(value, out var v)) return requested;

        var m = Between.Match(referenceRange);
        if (m.Success && TryNumber(m.Groups[1].Value, out var lo) && TryNumber(m.Groups[2].Value, out var hi))
            return v < lo ? LaboratoryResultFlag.Low : v > hi ? LaboratoryResultFlag.High : LaboratoryResultFlag.Normal;

        m = Bound.Match(referenceRange);
        if (m.Success && TryNumber(m.Groups[2].Value, out var limit))
        {
            return m.Groups[1].Value switch
            {
                "<" => v < limit ? requested : LaboratoryResultFlag.High,
                "<=" or "≤" => v <= limit ? requested : LaboratoryResultFlag.High,
                ">" => v > limit ? requested : LaboratoryResultFlag.Low,
                _ => v >= limit ? requested : LaboratoryResultFlag.Low,
            };
        }
        return requested;
    }

    private static bool TryNumber(string s, out decimal d) =>
        decimal.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out d);
}

// ───────────────────────────── queries ─────────────────────────────

public sealed record GetLaboratoryCollectorsQuery : IRequest<IReadOnlyList<LaboratoryCollectorDto>>;

public sealed class GetLaboratoryCollectorsQueryHandler : IRequestHandler<GetLaboratoryCollectorsQuery, IReadOnlyList<LaboratoryCollectorDto>>
{
    private readonly IHrmsDbContext _db;
    public GetLaboratoryCollectorsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<LaboratoryCollectorDto>> Handle(GetLaboratoryCollectorsQuery request, CancellationToken ct) =>
        await _db.StaffMembers.AsNoTracking()
            .Where(x => x.IsActive && (x.StaffType == StaffType.Doctor || x.StaffType == StaffType.Nurse || x.StaffType == StaffType.Other))
            .OrderBy(x => x.FullName)
            .Select(x => new LaboratoryCollectorDto { StaffMemberId = x.Id, FullName = x.FullName, StaffType = x.StaffType })
            .ToListAsync(ct);
}

public sealed record GetLaboratoryOrdersQuery(
    int? PatientId, int? VisitId, int? DoctorId, LaboratoryOrderStatus? Status,
    DateTime? From, DateTime? To, int Page = 1, int PageSize = 20) : IRequest<LaboratoryOrderPage>;

public sealed class GetLaboratoryOrdersQueryHandler : IRequestHandler<GetLaboratoryOrdersQuery, LaboratoryOrderPage>
{
    private readonly IHrmsDbContext _db;
    public GetLaboratoryOrdersQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<LaboratoryOrderPage> Handle(GetLaboratoryOrdersQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 200);

        var q = _db.LaboratoryOrders.AsNoTracking();
        if (r.PatientId is int pid) q = q.Where(x => x.PatientId == pid);
        if (r.VisitId is int vid) q = q.Where(x => x.VisitId == vid);
        if (r.DoctorId is int did) q = q.Where(x => x.ReferringDoctorId == did);
        if (r.Status is LaboratoryOrderStatus st) q = q.Where(x => x.Status == st);
        if (r.From is DateTime f) q = q.Where(x => x.OrderedAt >= f);
        if (r.To is DateTime t) q = q.Where(x => x.OrderedAt <= t);

        var total = await q.CountAsync(ct);
        var ids = await q.OrderByDescending(x => x.OrderedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size).Select(x => x.Id).ToListAsync(ct);

        var orders = await _db.LaboratoryOrders.AsNoTracking()
            .Include(x => x.Items).ThenInclude(i => i.DiagnosticTest)
            .Include(x => x.Items).ThenInclude(i => i.Results)
            .Include(x => x.Samples)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(ct);

        return new LaboratoryOrderPage(
            orders.OrderByDescending(x => x.OrderedAt).ThenByDescending(x => x.Id).Select(Lab.ToDto).ToList(), total);
    }
}

public sealed record GetPatientLabHistoryQuery(int PatientId) : IRequest<IReadOnlyList<PatientLabHistoryRowDto>>;

public sealed class GetPatientLabHistoryQueryHandler : IRequestHandler<GetPatientLabHistoryQuery, IReadOnlyList<PatientLabHistoryRowDto>>
{
    private readonly IHrmsDbContext _db;
    public GetPatientLabHistoryQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<PatientLabHistoryRowDto>> Handle(GetPatientLabHistoryQuery request, CancellationToken ct) =>
        await _db.LaboratoryResults.AsNoTracking()
            .Where(r => r.LaboratoryOrderItem.LaboratoryOrder.PatientId == request.PatientId)
            .OrderByDescending(r => r.LaboratoryOrderItem.LaboratoryOrder.OrderedAt).ThenByDescending(r => r.Id)
            .Select(r => new PatientLabHistoryRowDto
            {
                LaboratoryOrderId = r.LaboratoryOrderItem.LaboratoryOrderId,
                OrderedAt = r.LaboratoryOrderItem.LaboratoryOrder.OrderedAt,
                TestName = r.LaboratoryOrderItem.DiagnosticTest.Name,
                Value = r.Value,
                Unit = r.Unit,
                ReferenceRange = r.ReferenceRange,
                Flag = r.Flag,
                Status = r.LaboratoryOrderItem.LaboratoryOrder.Status
            })
            .ToListAsync(ct);
}

// ───────────────────────────── create order ─────────────────────────────

public sealed record LaboratoryOrderItemInput(int DiagnosticTestId, string? Notes);

public sealed record CreateLaboratoryOrderCommand(
    int PatientId, int? VisitId, int? ReferringDoctorId, string? ClinicalIndication, LabPriority Priority,
    IReadOnlyList<LaboratoryOrderItemInput> Items) : IRequest<LaboratoryOrderDto>;

public sealed class CreateLaboratoryOrderCommandValidator : AbstractValidator<CreateLaboratoryOrderCommand>
{
    public CreateLaboratoryOrderCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.Items).NotEmpty().WithMessage("At least one laboratory test is required.");
        RuleFor(x => x.Items)
            .Must(items => items.Select(i => i.DiagnosticTestId).Distinct().Count() == items.Count)
            .WithMessage("The same test was selected twice.");
        RuleFor(x => x.ClinicalIndication).MaximumLength(1000);
        RuleFor(x => x.Priority).IsInEnum();
    }
}

public sealed class CreateLaboratoryOrderCommandHandler : IRequestHandler<CreateLaboratoryOrderCommand, LaboratoryOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public CreateLaboratoryOrderCommandHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<LaboratoryOrderDto> Handle(CreateLaboratoryOrderCommand r, CancellationToken ct)
    {
        // Patients are hospital-scoped: a patient of another hospital is simply "not found".
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct))
            throw new NotFoundException("Patient not found.");
        if (r.VisitId is int vid && !await _db.Visits.AnyAsync(v => v.Id == vid && v.PatientId == r.PatientId, ct))
            throw new InvalidOperationException("The visit does not belong to this patient.");
        if (r.ReferringDoctorId is int doc)
            await Lab.RequireStaffAsync(_db, doc, "referring doctor", ct);

        var ids = r.Items.Select(i => i.DiagnosticTestId).ToList();
        var tests = await _db.DiagnosticTests
            .Where(t => ids.Contains(t.Id) && t.Type == DiagnosticType.Lab && t.IsActive)
            .ToDictionaryAsync(t => t.Id, ct);
        if (tests.Count != ids.Count)
            throw new InvalidOperationException("One or more selected tests are invalid/inactive or not laboratory tests.");

        var order = new LaboratoryOrder
        {
            FacilityId = _facility.ActiveFacilityId,
            PatientId = r.PatientId,
            VisitId = r.VisitId,
            ReferringDoctorId = r.ReferringDoctorId,
            Priority = r.Priority,
            ClinicalIndication = string.IsNullOrWhiteSpace(r.ClinicalIndication) ? null : r.ClinicalIndication.Trim(),
            OrderedAt = _clock.UtcNow,
            Status = LaboratoryOrderStatus.Ordered
        };
        foreach (var item in r.Items)
        {
            var test = tests[item.DiagnosticTestId];
            order.Items.Add(new LaboratoryOrderItem
            {
                DiagnosticTestId = test.Id,
                DiagnosticTest = test,
                Price = test.Price,
                Notes = string.IsNullOrWhiteSpace(item.Notes) ? null : item.Notes.Trim()
            });
        }
        order.TotalAmount = order.Items.Sum(i => i.Price);

        _db.LaboratoryOrders.Add(order);
        await _db.SaveChangesAsync(ct);
        return Lab.ToDto(order);
    }
}

// ───────────────────────────── workflow commands ─────────────────────────────

public sealed record MarkLaboratoryOrderPaidCommand(int OrderId, string? PaymentMethod) : IRequest<Unit>;

public sealed class MarkLaboratoryOrderPaidCommandHandler : IRequestHandler<MarkLaboratoryOrderPaidCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    private readonly IMediator _mediator;
    public MarkLaboratoryOrderPaidCommandHandler(IHrmsDbContext db, IDateTime clock, IMediator mediator) { _db = db; _clock = clock; _mediator = mediator; }

    public async Task<Unit> Handle(MarkLaboratoryOrderPaidCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireHeaderAsync(_db, r.OrderId, ct);
        if (Lab.IsClosed(order.Status)) throw new InvalidOperationException("Cannot mark payment on this order status.");
        if (order.IsPaid) throw new InvalidOperationException("This order is already marked as paid.");

        // The money goes through billing like any other payment: an invoice for the tests, paid into the cashier's shift.
        var items = await _db.LaboratoryOrderItems.Include(i => i.DiagnosticTest).Where(i => i.LaboratoryOrderId == order.Id && i.Price > 0).ToListAsync(ct);
        var billedIds = items.Where(i => i.IsBilled).Select(i => i.Id).ToList();
        var invoiceIds = await _db.InvoiceItems.Where(x => x.LaboratoryOrderItemId != null && billedIds.Contains(x.LaboratoryOrderItemId.Value))
            .Select(x => x.InvoiceId).Distinct().ToListAsync(ct);
        var billed = await _db.Invoices.Where(i => invoiceIds.Contains(i.Id) && i.Status != HrmsH.Domain.Billing.InvoiceStatus.Cancelled).ToListAsync(ct);
        foreach (var existing in billed)
            if (await HrmsH.Application.Billing.Payments.PaymentRules.OutstandingAsync(_db, existing, ct) > 0)
                throw new InvalidOperationException($"The tests are on invoice {existing.InvoiceNumber}; record the payment there.");

        var unbilled = items.Where(i => !i.IsBilled).ToList();
        if (unbilled.Count > 0)
        {
            var invoice = await _mediator.Send(new HrmsH.Application.Billing.Invoices.Commands.CreateInvoiceCommand(order.FacilityId, order.PatientId, null,
                unbilled.Select(i => new HrmsH.Application.Billing.Invoices.Commands.InvoiceLineInput(null, i.Id, null, null, i.DiagnosticTest.Name, i.Price, 1)).ToList()), ct);
            await _mediator.Send(new HrmsH.Application.Billing.Payments.Commands.AddPaymentCommand(order.FacilityId, invoice.Id, invoice.TotalAmount, r.PaymentMethod, null, null), ct);
        }

        order.IsPaid = true;
        order.PaidAt = _clock.UtcNow;
        order.PaymentMethod = string.IsNullOrWhiteSpace(r.PaymentMethod) ? null : r.PaymentMethod.Trim();
        if (order.Status == LaboratoryOrderStatus.Ordered) order.Status = LaboratoryOrderStatus.Paid;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

/// <summary>Records a collected tube. An empty <see cref="SampleBarcode"/> gets an automatic one (S00000123) for the printed label.</summary>
public sealed record CollectLaboratorySampleCommand(int OrderId, string SampleType, DateTime? CollectedAt, int CollectedById, string? SampleBarcode)
    : IRequest<LaboratorySampleDto>;

public sealed class CollectLaboratorySampleCommandValidator : AbstractValidator<CollectLaboratorySampleCommand>
{
    public CollectLaboratorySampleCommandValidator()
    {
        RuleFor(x => x.SampleType).NotEmpty().MaximumLength(100);
        RuleFor(x => x.SampleBarcode).MaximumLength(100);
        RuleFor(x => x.CollectedById).GreaterThan(0).WithMessage("Select who collected the sample.");
    }
}

public sealed class CollectLaboratorySampleCommandHandler : IRequestHandler<CollectLaboratorySampleCommand, LaboratorySampleDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public CollectLaboratorySampleCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<LaboratorySampleDto> Handle(CollectLaboratorySampleCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireHeaderAsync(_db, r.OrderId, ct);
        if (Lab.IsClosed(order.Status)) throw new InvalidOperationException("Cannot collect sample for this order status.");
        await Lab.RequireStaffAsync(_db, r.CollectedById, "sample collector", ct);

        var collectedAt = r.CollectedAt ?? _clock.UtcNow;
        if (collectedAt > _clock.UtcNow.AddMinutes(5)) throw new InvalidOperationException("Collection time cannot be in the future.");
        if (collectedAt < order.OrderedAt.AddMinutes(-5)) throw new InvalidOperationException("Collection time cannot be before the order was placed.");

        var barcode = r.SampleBarcode?.Trim();
        if (!string.IsNullOrEmpty(barcode) && await _db.LaboratorySamples.AnyAsync(s => s.SampleBarcode == barcode, ct))
            throw new InvalidOperationException($"Barcode {barcode} is already used by another sample.");

        var sample = new LaboratorySample
        {
            LaboratoryOrderId = order.Id,
            SampleType = r.SampleType.Trim(),
            CollectedAt = collectedAt,
            CollectedById = r.CollectedById,
            SampleBarcode = string.IsNullOrEmpty(barcode) ? SampleBarcodes.Placeholder() : barcode
        };
        _db.LaboratorySamples.Add(sample);

        // A second tube for an order already in the analyser must not move it backwards.
        if (order.Status is LaboratoryOrderStatus.Ordered or LaboratoryOrderStatus.Paid)
            order.Status = LaboratoryOrderStatus.SampleCollected;
        await _db.SaveChangesAsync(ct);
        if (string.IsNullOrEmpty(barcode)) await SampleBarcodes.AssignAsync(_db, [sample], ct);
        return Lab.ToDto(sample);
    }
}

public sealed record StartLaboratoryProcessingCommand(int OrderId) : IRequest<Unit>;

public sealed class StartLaboratoryProcessingCommandHandler : IRequestHandler<StartLaboratoryProcessingCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    public StartLaboratoryProcessingCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task<Unit> Handle(StartLaboratoryProcessingCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireHeaderAsync(_db, r.OrderId, ct);
        if (order.Status is not (LaboratoryOrderStatus.SampleCollected or LaboratoryOrderStatus.ReTest))
            throw new InvalidOperationException("Order must be in SampleCollected or ReTest status.");
        order.Status = LaboratoryOrderStatus.InProcess;
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed record EnterLaboratoryResultCommand(
    int OrderId, int LaboratoryOrderItemId, int LaboratorySampleId, string Value, string? Unit, string? ReferenceRange,
    LaboratoryResultFlag Flag, int EnteredById) : IRequest<LaboratoryOrderDto>;

public sealed class EnterLaboratoryResultCommandValidator : AbstractValidator<EnterLaboratoryResultCommand>
{
    public EnterLaboratoryResultCommandValidator()
    {
        RuleFor(x => x.Value).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Unit).MaximumLength(50);
        RuleFor(x => x.ReferenceRange).MaximumLength(200);
        RuleFor(x => x.Flag).IsInEnum();
        RuleFor(x => x.EnteredById).GreaterThan(0).WithMessage("Select who entered the result.");
    }
}

public sealed class EnterLaboratoryResultCommandHandler : IRequestHandler<EnterLaboratoryResultCommand, LaboratoryOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public EnterLaboratoryResultCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<LaboratoryOrderDto> Handle(EnterLaboratoryResultCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireAsync(_db, r.OrderId, ct);
        if (Lab.IsClosed(order.Status)) throw new InvalidOperationException("Cannot enter result for this order status.");
        if (order.Status == LaboratoryOrderStatus.Validated)
            throw new InvalidOperationException("Results are validated. Request a re-test to change them.");
        if (order.Samples.Count == 0) throw new InvalidOperationException("Cannot enter result without collected sample.");

        var item = order.Items.FirstOrDefault(i => i.Id == r.LaboratoryOrderItemId)
                   ?? throw new InvalidOperationException("Laboratory order item not found.");
        var sample = order.Samples.FirstOrDefault(s => s.Id == r.LaboratorySampleId)
                     ?? throw new InvalidOperationException("Laboratory sample not found for this order.");
        await Lab.RequireStaffAsync(_db, r.EnteredById, "staff member", ct);

        var flag = LabFlagRules.Resolve(r.Value, r.ReferenceRange, r.Flag, item.DiagnosticTest?.CriticalLow, item.DiagnosticTest?.CriticalHigh);
        var existing = item.Results.FirstOrDefault(x => x.LaboratorySampleId == sample.Id);
        if (existing is null)
        {
            existing = new LaboratoryResult { LaboratoryOrderItemId = item.Id, LaboratorySampleId = sample.Id };
            item.Results.Add(existing);
        }
        existing.Value = r.Value.Trim();
        existing.Unit = string.IsNullOrWhiteSpace(r.Unit) ? null : r.Unit.Trim();
        existing.ReferenceRange = string.IsNullOrWhiteSpace(r.ReferenceRange) ? null : r.ReferenceRange.Trim();
        existing.Flag = flag;
        existing.EnteredById = r.EnteredById;
        existing.EnteredAt = _clock.UtcNow;
        await LabCriticalAlerts.SyncAsync(_db, _clock, order, item, existing, ct);

        // Completed only once every test of the order has a result; until then it stays in process.
        order.Status = order.Items.All(i => i.Results.Count > 0)
            ? LaboratoryOrderStatus.Completed
            : LaboratoryOrderStatus.InProcess;
        await _db.SaveChangesAsync(ct);
        return Lab.ToDto(order);
    }
}

public sealed record ValidateLaboratoryResultsCommand(int OrderId, int ValidatedById) : IRequest<Unit>;

public sealed class ValidateLaboratoryResultsCommandHandler : IRequestHandler<ValidateLaboratoryResultsCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public ValidateLaboratoryResultsCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<Unit> Handle(ValidateLaboratoryResultsCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireAsync(_db, r.OrderId, ct);
        if (order.Status == LaboratoryOrderStatus.Validated) throw new InvalidOperationException("Results are already validated.");
        if (order.Items.Count == 0) throw new InvalidOperationException("Order has no laboratory items.");

        // Name the tests that still lack a result: more useful than "wrong status".
        var missing = order.Items.Where(i => i.Results.Count == 0).Select(i => i.DiagnosticTest.Name).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException($"Cannot validate. Missing results for: {string.Join(", ", missing)}.");
        if (order.Status != LaboratoryOrderStatus.Completed)
            throw new InvalidOperationException("Only completed orders can be validated.");
        if (r.ValidatedById <= 0) throw new InvalidOperationException("Select who validates the results.");
        await Lab.RequireStaffAsync(_db, r.ValidatedById, "validator", ct);

        order.ValidatedById = r.ValidatedById;
        order.ValidatedAt = _clock.UtcNow;
        order.Status = LaboratoryOrderStatus.Validated;
        // "Results ready" goes out only when the hospital has switched that notification on.
        await HrmsH.Application.Messaging.PatientNotifications.QueueAsync(_db, HrmsH.Domain.Messaging.NotificationKind.ResultReady,
            order.PatientId, order.Id, new Dictionary<string, string?>
            {
                ["orderNumber"] = "LAB-" + order.Id.ToString("D6"),
                ["date"] = TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).ToString("dd.MM.yyyy"),
            }, ct);
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public enum LaboratoryOrderTransition { Deliver, Cancel, Retest }

public sealed record ChangeLaboratoryOrderStatusCommand(int OrderId, LaboratoryOrderTransition Transition) : IRequest<Unit>;

public sealed class ChangeLaboratoryOrderStatusCommandHandler : IRequestHandler<ChangeLaboratoryOrderStatusCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public ChangeLaboratoryOrderStatusCommandHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<Unit> Handle(ChangeLaboratoryOrderStatusCommand r, CancellationToken ct)
    {
        var order = await Lab.RequireHeaderAsync(_db, r.OrderId, ct);
        switch (r.Transition)
        {
            case LaboratoryOrderTransition.Deliver:
                if (order.Status != LaboratoryOrderStatus.Validated)
                    throw new InvalidOperationException("Only validated orders can be delivered.");
                order.Status = LaboratoryOrderStatus.Delivered;
                order.DeliveredAt = _clock.UtcNow;
                break;
            case LaboratoryOrderTransition.Cancel:
                if (order.Status is not (LaboratoryOrderStatus.Ordered or LaboratoryOrderStatus.Paid))
                    throw new InvalidOperationException("Order can be cancelled only before sample collection.");
                order.Status = LaboratoryOrderStatus.Cancelled;
                break;
            case LaboratoryOrderTransition.Retest:
                if (order.Status is not (LaboratoryOrderStatus.Completed or LaboratoryOrderStatus.Validated or LaboratoryOrderStatus.Delivered))
                    throw new InvalidOperationException("Re-test can be requested only after completed/validated/delivered.");
                order.Status = LaboratoryOrderStatus.ReTest;
                // The previous validation no longer covers the new results.
                order.ValidatedAt = null;
                order.ValidatedById = null;
                order.DeliveredAt = null;
                break;
            default:
                throw new InvalidOperationException("Unknown transition.");
        }
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
