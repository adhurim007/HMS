using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Pharmacy.Purchases.Commands;
using HrmsH.Domain.Pharmacy;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Procurement;

// ============================== DTOs ==============================

public sealed record SupplierDto(int Id, string Name, string? Code, string? ContactPerson, string? Phone, string? Email,
    string? Address, int LeadTimeDays, bool IsActive);

public sealed record ReorderSuggestionDto(int ProductId, string ProductCode, string ProductName, string? Unit, int OnHand,
    int ReorderLevel, int OnOrder, int SuggestedQuantity, decimal? LastUnitCost);

public sealed record PurchaseOrderLineDto(int Id, int ProductId, string ProductName, int QuantityOrdered, int QuantityReceived,
    int QuantityOutstanding, decimal UnitPrice, decimal LineTotal);

public sealed class PurchaseOrderDto
{
    public int Id { get; init; }
    public required string OrderNumber { get; init; }
    public int SupplierId { get; init; }
    public string SupplierName { get; init; } = string.Empty;
    public PurchaseOrderStatus Status { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? OrderedAt { get; init; }
    public DateTime? ExpectedAt { get; init; }
    public DateTime? ReceivedAt { get; init; }
    public string? Notes { get; init; }
    public string? CreatedByName { get; init; }
    public decimal TotalAmount { get; init; }
    public bool IsLate { get; init; }
    public IReadOnlyList<PurchaseOrderLineDto> Lines { get; init; } = [];
}

internal static class ProcurementQueries
{
    public static async Task<PurchaseOrderDto> LoadAsync(IHrmsDbContext db, int id, DateTime nowUtc, CancellationToken ct)
    {
        var po = await db.PurchaseOrders.AsNoTracking()
            .Include(p => p.Supplier)
            .Include(p => p.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException("Purchase order not found.");
        return ToDto(po, nowUtc);
    }

    public static PurchaseOrderDto ToDto(PurchaseOrder po, DateTime nowUtc) => new()
    {
        Id = po.Id,
        OrderNumber = po.OrderNumber,
        SupplierId = po.SupplierId,
        SupplierName = po.Supplier?.Name ?? "",
        Status = po.Status,
        CreatedAt = po.CreatedAt,
        OrderedAt = po.OrderedAt,
        ExpectedAt = po.ExpectedAt,
        ReceivedAt = po.ReceivedAt,
        Notes = po.Notes,
        CreatedByName = po.CreatedByName,
        TotalAmount = po.TotalAmount,
        IsLate = po.ExpectedAt is DateTime e && e.Date < nowUtc.Date &&
                 po.Status is PurchaseOrderStatus.Ordered or PurchaseOrderStatus.PartiallyReceived,
        Lines = po.Lines.Where(l => !l.IsDeleted).OrderBy(l => l.Product?.Name)
            .Select(l => new PurchaseOrderLineDto(l.Id, l.ProductId, l.Product?.Name ?? "", l.QuantityOrdered, l.QuantityReceived,
                l.QuantityOutstanding, l.UnitPrice, l.LineTotal)).ToList()
    };
}

// ============================== Suppliers ==============================

public sealed record GetSuppliersQuery(bool IncludeInactive = false) : IRequest<IReadOnlyList<SupplierDto>>;

public sealed class GetSuppliersQueryHandler : IRequestHandler<GetSuppliersQuery, IReadOnlyList<SupplierDto>>
{
    private readonly IHrmsDbContext _db;
    public GetSuppliersQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<SupplierDto>> Handle(GetSuppliersQuery r, CancellationToken ct) =>
        await _db.Suppliers.AsNoTracking()
            .Where(s => r.IncludeInactive || s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new SupplierDto(s.Id, s.Name, s.Code, s.ContactPerson, s.Phone, s.Email, s.Address, s.LeadTimeDays, s.IsActive))
            .ToListAsync(ct);
}

public sealed record SaveSupplierCommand(int? Id, string Name, string? Code, string? ContactPerson, string? Phone, string? Email,
    string? Address, int LeadTimeDays, bool IsActive) : IRequest<int>;

public sealed class SaveSupplierCommandValidator : AbstractValidator<SaveSupplierCommand>
{
    public SaveSupplierCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code).MaximumLength(30);
        RuleFor(x => x.ContactPerson).MaximumLength(150);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).MaximumLength(200).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.LeadTimeDays).InclusiveBetween(0, 120);
    }
}

public sealed class SaveSupplierCommandHandler : IRequestHandler<SaveSupplierCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public SaveSupplierCommandHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<int> Handle(SaveSupplierCommand r, CancellationToken ct)
    {
        var s = r.Id is int id
            ? await _db.Suppliers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Supplier not found.")
            : new Supplier { HospitalId = _user.IsSuperAdmin ? null : _user.HospitalId };
        s.Name = r.Name.Trim();
        s.Code = r.Code?.Trim();
        s.ContactPerson = r.ContactPerson?.Trim();
        s.Phone = r.Phone?.Trim();
        s.Email = r.Email?.Trim();
        s.Address = r.Address?.Trim();
        s.LeadTimeDays = r.LeadTimeDays;
        s.IsActive = r.IsActive;
        if (r.Id is null)
            _db.Suppliers.Add(s);
        await _db.SaveChangesAsync(ct);
        return s.Id;
    }
}

// ============================== Reorder suggestions ==============================

/// <summary>
/// Products at or below their reorder level, with a suggested order quantity that brings stock back to
/// twice the reorder level, minus what is already on open purchase orders.
/// </summary>
public sealed record GetReorderSuggestionsQuery : IRequest<IReadOnlyList<ReorderSuggestionDto>>;

public sealed class GetReorderSuggestionsQueryHandler : IRequestHandler<GetReorderSuggestionsQuery, IReadOnlyList<ReorderSuggestionDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetReorderSuggestionsQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<IReadOnlyList<ReorderSuggestionDto>> Handle(GetReorderSuggestionsQuery r, CancellationToken ct)
    {
        var today = _clock.UtcNow.Date;
        var rows = await _db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.ReorderLevel != null)
            .Select(p => new
            {
                p.Id, p.Code, p.Name, p.Unit, Reorder = p.ReorderLevel!.Value,
                OnHand = p.Batches.Where(b => b.ExpiryDate == null || b.ExpiryDate >= today).Sum(b => (int?)b.QuantityOnHand) ?? 0,
                OnOrder = _db.PurchaseOrderLines
                    .Where(l => l.ProductId == p.Id &&
                                (l.PurchaseOrder.Status == PurchaseOrderStatus.Draft || l.PurchaseOrder.Status == PurchaseOrderStatus.Ordered ||
                                 l.PurchaseOrder.Status == PurchaseOrderStatus.PartiallyReceived))
                    .Sum(l => (int?)(l.QuantityOrdered - l.QuantityReceived)) ?? 0,
                LastCost = p.Batches.Where(b => b.UnitCost != null).OrderByDescending(b => b.Id).Select(b => b.UnitCost).FirstOrDefault()
            })
            .ToListAsync(ct);

        return rows
            .Where(x => x.OnHand <= x.Reorder)
            .Select(x => new ReorderSuggestionDto(x.Id, x.Code, x.Name, x.Unit, x.OnHand, x.Reorder, x.OnOrder,
                Math.Max(0, x.Reorder * 2 - x.OnHand - x.OnOrder), x.LastCost))
            .OrderByDescending(x => x.SuggestedQuantity > 0).ThenBy(x => x.OnHand - x.ReorderLevel)
            .ToList();
    }
}

// ============================== Purchase orders ==============================

public sealed record PurchaseOrderLineInput(int ProductId, int Quantity, decimal UnitPrice);

public sealed record CreatePurchaseOrderCommand(int SupplierId, DateTime? ExpectedAt, string? Notes, IReadOnlyList<PurchaseOrderLineInput> Lines)
    : IRequest<PurchaseOrderDto>;

public sealed class CreatePurchaseOrderCommandValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderCommandValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(i => i.ProductId).GreaterThan(0);
            l.RuleFor(i => i.Quantity).InclusiveBetween(1, 1_000_000);
            l.RuleFor(i => i.UnitPrice).GreaterThanOrEqualTo(0);
        });
        RuleFor(x => x.Lines).Must(l => l.Select(i => i.ProductId).Distinct().Count() == l.Count)
            .When(x => x.Lines is { Count: > 0 }).WithMessage("Each product may appear only once per order.");
    }
}

public sealed class CreatePurchaseOrderCommandHandler : IRequestHandler<CreatePurchaseOrderCommand, PurchaseOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public CreatePurchaseOrderCommandHandler(IHrmsDbContext db, IFacilityContextService facility, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _user = user;
        _clock = clock;
    }

    public async Task<PurchaseOrderDto> Handle(CreatePurchaseOrderCommand r, CancellationToken ct)
    {
        var facilityId = _facility.ActiveFacilityId ?? throw new InvalidOperationException("Select the facility (pharmacy) the order is for.");
        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == r.SupplierId && s.IsActive, ct)
            ?? throw new NotFoundException("Supplier not found or inactive.");

        var ids = r.Lines.Select(l => l.ProductId).ToList();
        var products = await _db.Products.Where(p => ids.Contains(p.Id) && p.IsActive).Select(p => p.Id).ToListAsync(ct);
        var missing = ids.Except(products).FirstOrDefault();
        if (missing != 0)
            throw new NotFoundException($"Product {missing} not found or inactive.");

        var po = new PurchaseOrder
        {
            OrderNumber = "PO-TMP-" + Guid.NewGuid().ToString("N")[..8],
            FacilityId = facilityId,
            SupplierId = supplier.Id,
            Status = PurchaseOrderStatus.Draft,
            ExpectedAt = r.ExpectedAt?.Date,
            Notes = r.Notes?.Trim(),
            CreatedByName = _user.UserName
        };
        foreach (var l in r.Lines)
        {
            po.Lines.Add(new PurchaseOrderLine
            {
                ProductId = l.ProductId,
                QuantityOrdered = l.Quantity,
                UnitPrice = l.UnitPrice,
                LineTotal = Math.Round(l.Quantity * l.UnitPrice, 2)
            });
        }
        po.TotalAmount = po.Lines.Sum(l => l.LineTotal);

        _db.PurchaseOrders.Add(po);
        await _db.SaveChangesAsync(ct);
        po.OrderNumber = $"PO-{_clock.UtcNow:yyyy}-{po.Id:D5}";
        await _db.SaveChangesAsync(ct);

        return await ProcurementQueries.LoadAsync(_db, po.Id, _clock.UtcNow, ct);
    }
}

public enum PurchaseOrderAction
{
    Send = 0,
    Cancel = 1,
    Close = 2
}

/// <summary>Send a draft to the supplier, cancel an order with nothing received, or close a partly received order.</summary>
public sealed record ChangePurchaseOrderCommand(int OrderId, PurchaseOrderAction Action) : IRequest<PurchaseOrderDto>;

public sealed class ChangePurchaseOrderCommandHandler : IRequestHandler<ChangePurchaseOrderCommand, PurchaseOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public ChangePurchaseOrderCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PurchaseOrderDto> Handle(ChangePurchaseOrderCommand r, CancellationToken ct)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Supplier).FirstOrDefaultAsync(p => p.Id == r.OrderId, ct)
            ?? throw new NotFoundException("Purchase order not found.");
        var now = _clock.UtcNow;

        switch (r.Action)
        {
            case PurchaseOrderAction.Send:
                if (po.Status != PurchaseOrderStatus.Draft)
                    throw new InvalidOperationException("Only draft orders can be sent.");
                po.Status = PurchaseOrderStatus.Ordered;
                po.OrderedAt = now;
                po.ExpectedAt ??= now.Date.AddDays(po.Supplier.LeadTimeDays);
                break;
            case PurchaseOrderAction.Cancel:
                if (po.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Ordered))
                    throw new InvalidOperationException("Only orders with nothing received can be cancelled.");
                po.Status = PurchaseOrderStatus.Cancelled;
                break;
            case PurchaseOrderAction.Close:
                if (po.Status != PurchaseOrderStatus.PartiallyReceived)
                    throw new InvalidOperationException("Only partly received orders can be closed.");
                po.Status = PurchaseOrderStatus.Received;
                po.ReceivedAt = now;
                break;
            default:
                throw new InvalidOperationException("Unknown action.");
        }

        await _db.SaveChangesAsync(ct);
        return await ProcurementQueries.LoadAsync(_db, po.Id, now, ct);
    }
}

public sealed record ReceiveLineInput(int LineId, int Quantity, string? BatchNumber, DateTime ExpiryDate, decimal? UnitPrice);

/// <summary>
/// Goods arrived for an order: records a pharmacy purchase invoice (which creates the stock batches and movements)
/// and updates the received quantities and the order status.
/// </summary>
public sealed record ReceivePurchaseOrderCommand(int OrderId, string? SupplierInvoiceReference, decimal PaidAmount, IReadOnlyList<ReceiveLineInput> Lines)
    : IRequest<PurchaseOrderDto>;

public sealed class ReceivePurchaseOrderCommandValidator : AbstractValidator<ReceivePurchaseOrderCommand>
{
    public ReceivePurchaseOrderCommandValidator()
    {
        RuleFor(x => x.Lines).NotEmpty();
        RuleFor(x => x.SupplierInvoiceReference).MaximumLength(100);
        RuleFor(x => x.PaidAmount).GreaterThanOrEqualTo(0);
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(i => i.Quantity).GreaterThan(0);
            l.RuleFor(i => i.BatchNumber).MaximumLength(100);
            l.RuleFor(i => i.UnitPrice).GreaterThanOrEqualTo(0).When(i => i.UnitPrice.HasValue);
        });
    }
}

public sealed class ReceivePurchaseOrderCommandHandler : IRequestHandler<ReceivePurchaseOrderCommand, PurchaseOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IMediator _mediator;
    private readonly IDateTime _clock;

    public ReceivePurchaseOrderCommandHandler(IHrmsDbContext db, IMediator mediator, IDateTime clock)
    {
        _db = db;
        _mediator = mediator;
        _clock = clock;
    }

    public async Task<PurchaseOrderDto> Handle(ReceivePurchaseOrderCommand r, CancellationToken ct)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Lines).Include(p => p.Supplier)
            .FirstOrDefaultAsync(p => p.Id == r.OrderId, ct)
            ?? throw new NotFoundException("Purchase order not found.");
        if (po.Status is not (PurchaseOrderStatus.Ordered or PurchaseOrderStatus.PartiallyReceived))
            throw new InvalidOperationException("Goods can only be received for orders that were sent to the supplier.");

        var items = new List<PharmacyPurchaseInvoiceItemInput>();
        foreach (var input in r.Lines)
        {
            var line = po.Lines.FirstOrDefault(l => l.Id == input.LineId)
                ?? throw new NotFoundException($"Order line {input.LineId} not found on {po.OrderNumber}.");
            if (input.Quantity > line.QuantityOutstanding)
                throw new InvalidOperationException($"Only {line.QuantityOutstanding} still outstanding for line {line.Id}.");
            items.Add(new PharmacyPurchaseInvoiceItemInput(line.ProductId, input.BatchNumber?.Trim(), input.ExpiryDate.Date,
                input.Quantity, input.UnitPrice ?? line.UnitPrice));
            line.QuantityReceived += input.Quantity;
        }

        // The purchase invoice creates batches, stock movements and the supplier invoice (same transaction).
        await _mediator.Send(new CreatePurchaseInvoiceCommand(_clock.UtcNow, po.Supplier.Name,
            string.IsNullOrWhiteSpace(r.SupplierInvoiceReference) ? po.OrderNumber : r.SupplierInvoiceReference.Trim(),
            r.PaidAmount, items, po.SupplierId, po.Id), ct);

        var allIn = po.Lines.Where(l => !l.IsDeleted).All(l => l.QuantityOutstanding == 0);
        po.Status = allIn ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
        if (allIn)
            po.ReceivedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(ct);

        return await ProcurementQueries.LoadAsync(_db, po.Id, _clock.UtcNow, ct);
    }
}

public sealed record GetPurchaseOrdersQuery(PurchaseOrderStatus? Status, int? SupplierId, int Page = 1, int PageSize = 25)
    : IRequest<PagedResult<PurchaseOrderDto>>;

public sealed class GetPurchaseOrdersQueryHandler : IRequestHandler<GetPurchaseOrdersQuery, PagedResult<PurchaseOrderDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public GetPurchaseOrdersQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _facility = facility;
        _clock = clock;
    }

    public async Task<PagedResult<PurchaseOrderDto>> Handle(GetPurchaseOrdersQuery r, CancellationToken ct)
    {
        var q = _db.PurchaseOrders.AsNoTracking();
        if (_facility.ActiveFacilityId is int f)
            q = q.Where(p => p.FacilityId == f);
        if (r.Status.HasValue)
            q = q.Where(p => p.Status == r.Status.Value);
        if (r.SupplierId.HasValue)
            q = q.Where(p => p.SupplierId == r.SupplierId.Value);

        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var rows = await q.Include(p => p.Supplier).Include(p => p.Lines).ThenInclude(l => l.Product)
            .OrderByDescending(p => p.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var now = _clock.UtcNow;
        return new PagedResult<PurchaseOrderDto> { Items = rows.Select(p => ProcurementQueries.ToDto(p, now)).ToList(), TotalCount = total };
    }
}

public sealed record GetPurchaseOrderQuery(int Id) : IRequest<PurchaseOrderDto>;

public sealed class GetPurchaseOrderQueryHandler : IRequestHandler<GetPurchaseOrderQuery, PurchaseOrderDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetPurchaseOrderQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<PurchaseOrderDto> Handle(GetPurchaseOrderQuery r, CancellationToken ct) =>
        ProcurementQueries.LoadAsync(_db, r.Id, _clock.UtcNow, ct);
}

// ============================== PDF ==============================

public sealed record PurchaseOrderPrintModel(DocumentHeader Header, PurchaseOrderDto Order, SupplierDto Supplier, DateTime PrintedAt, string? PrintedBy);

public interface IPurchaseOrderRenderer
{
    byte[] RenderPurchaseOrder(PurchaseOrderPrintModel model);
}

public sealed record GetPurchaseOrderPdfQuery(int Id) : IRequest<PdfDocumentResult>;

public sealed class GetPurchaseOrderPdfQueryHandler : IRequestHandler<GetPurchaseOrderPdfQuery, PdfDocumentResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IPurchaseOrderRenderer _renderer;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public GetPurchaseOrderPdfQueryHandler(IHrmsDbContext db, IPurchaseOrderRenderer renderer, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _renderer = renderer;
        _user = user;
        _clock = clock;
    }

    public async Task<PdfDocumentResult> Handle(GetPurchaseOrderPdfQuery r, CancellationToken ct)
    {
        var order = await ProcurementQueries.LoadAsync(_db, r.Id, _clock.UtcNow, ct);
        var s = await _db.Suppliers.AsNoTracking().FirstAsync(x => x.Id == order.SupplierId, ct);
        var po = await _db.PurchaseOrders.AsNoTracking().Where(x => x.Id == r.Id).Select(x => x.FacilityId).FirstAsync(ct);
        var facility = await _db.Facilities.AsNoTracking().Where(f => f.Id == po)
            .Select(f => new { f.Name, Hospital = f.Hospital.Name, f.Hospital.Address }).FirstOrDefaultAsync(ct);

        var model = new PurchaseOrderPrintModel(
            new DocumentHeader(facility?.Hospital ?? "Hospital", facility?.Address, facility?.Name),
            order,
            new SupplierDto(s.Id, s.Name, s.Code, s.ContactPerson, s.Phone, s.Email, s.Address, s.LeadTimeDays, s.IsActive),
            TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone),
            _user.UserName);
        return new PdfDocumentResult($"{order.OrderNumber}.pdf", _renderer.RenderPurchaseOrder(model));
    }
}
