using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Pharmacy.Stock.Facilities;
using HrmsH.Domain.Pharmacy;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Stock.Transfers;

// ───────────────────────────── DTOs ─────────────────────────────

public sealed record StockTransferPickDto(int SourceBatchId, string? BatchNumber, DateTime? ExpiryDate, int Quantity);

public sealed record StockTransferLineDto(int Id, int ProductId, string ProductCode, string ProductName, string? Unit,
    int QuantityRequested, int QuantityShipped, IReadOnlyList<StockTransferPickDto> Picks);

/// <param name="Direction">"in" when the active facility receives it, "out" when it sends it, "" with no facility chosen.</param>
public sealed record StockTransferDto(
    int Id, string Number, int FromFacilityId, string FromFacilityName, int ToFacilityId, string ToFacilityName,
    StockTransferStatus Status, string Direction,
    DateTime RequestedAt, string? RequestedByName, string? RequestNote,
    DateTime? ShippedAt, string? ShippedByName, DateTime? ReceivedAt, string? ReceivedByName, string? ReceiveNote,
    DateTime? CancelledAt, string? CancelledByName, string? CancelReason,
    IReadOnlyList<StockTransferLineDto> Lines);

public sealed record TransferLineInput(int ProductId, int Quantity);

internal static class StockTransfers
{
    public const int MaxLines = 100;

    public static async Task<StockTransferDto> LoadAsync(IHrmsDbContext db, int id, int? activeFacility, CancellationToken ct) =>
        (await ListAsync(db, db.StockTransfers.Where(t => t.Id == id), activeFacility, ct)).SingleOrDefault()
        ?? throw new NotFoundException(Tr.T("Transfer not found."));

    public static async Task<List<StockTransferDto>> ListAsync(IHrmsDbContext db, IQueryable<StockTransfer> q, int? activeFacility, CancellationToken ct)
    {
        var rows = await q.AsNoTracking()
            .Include(t => t.Lines).ThenInclude(l => l.Product)
            .Include(t => t.Lines).ThenInclude(l => l.Picks)
            .ToListAsync(ct);
        var ids = rows.SelectMany(t => new[] { t.FromFacilityId, t.ToFacilityId }).Distinct().ToList();
        var names = await db.Facilities.AsNoTracking().IgnoreQueryFilters().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Name, ct);

        return rows.Select(t => new StockTransferDto(
            t.Id, t.Number, t.FromFacilityId, names.GetValueOrDefault(t.FromFacilityId, "?"), t.ToFacilityId, names.GetValueOrDefault(t.ToFacilityId, "?"),
            t.Status,
            activeFacility == t.ToFacilityId ? "in" : activeFacility == t.FromFacilityId ? "out" : "",
            t.RequestedAt, t.RequestedByName, t.RequestNote, t.ShippedAt, t.ShippedByName, t.ReceivedAt, t.ReceivedByName, t.ReceiveNote,
            t.CancelledAt, t.CancelledByName, t.CancelReason,
            t.Lines.OrderBy(l => l.Product.Name).Select(l => new StockTransferLineDto(
                l.Id, l.ProductId, l.Product.Code, l.Product.Name, l.Product.Unit, l.QuantityRequested, l.QuantityShipped,
                l.Picks.OrderBy(p => p.ExpiryDate ?? DateTime.MaxValue).Select(p => new StockTransferPickDto(p.SourceBatchId, p.BatchNumber, p.ExpiryDate, p.Quantity)).ToList()
            )).ToList())).ToList();
    }

    public static async Task<StockTransfer> GetAsync(IHrmsDbContext db, int id, CancellationToken ct) =>
        await db.StockTransfers.Include(t => t.Lines).ThenInclude(l => l.Picks).FirstOrDefaultAsync(t => t.Id == id, ct)
        ?? throw new NotFoundException(Tr.T("Transfer not found."));

    public static async Task<string> FacilityNameAsync(IHrmsDbContext db, int id, CancellationToken ct) =>
        await db.Facilities.AsNoTracking().Where(f => f.Id == id).Select(f => f.Name).FirstOrDefaultAsync(ct) ?? "?";
}

// ───────────────────────────── queries ─────────────────────────────

/// <param name="Open">Only requested and shipped transfers (what still needs someone to act).</param>
public sealed record GetStockTransfersQuery(bool Open = true, int Take = 100) : IRequest<IReadOnlyList<StockTransferDto>>;

public sealed class GetStockTransfersQueryHandler : IRequestHandler<GetStockTransfersQuery, IReadOnlyList<StockTransferDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    public GetStockTransfersQueryHandler(IHrmsDbContext db, IFacilityContextService facility) { _db = db; _facility = facility; }

    public async Task<IReadOnlyList<StockTransferDto>> Handle(GetStockTransfersQuery r, CancellationToken ct)
    {
        var q = _db.StockTransfers.AsQueryable();
        if (_facility.ActiveFacilityId is int f) q = q.Where(t => t.FromFacilityId == f || t.ToFacilityId == f);
        if (r.Open) q = q.Where(t => t.Status == StockTransferStatus.Requested || t.Status == StockTransferStatus.Shipped);
        q = q.OrderByDescending(t => t.RequestedAt).Take(Math.Clamp(r.Take, 1, 500));
        return await StockTransfers.ListAsync(_db, q, _facility.ActiveFacilityId, ct);
    }
}

// ───────────────────────────── request ─────────────────────────────

/// <summary>The receiving facility (the one asked for, else the active one) asks another facility for stock.</summary>
public sealed record RequestStockTransferCommand(int FromFacilityId, int? ToFacilityId, string? Note, IReadOnlyList<TransferLineInput> Lines)
    : IRequest<StockTransferDto>;

public sealed class RequestStockTransferCommandValidator : AbstractValidator<RequestStockTransferCommand>
{
    public RequestStockTransferCommandValidator()
    {
        RuleFor(x => x.FromFacilityId).GreaterThan(0).WithMessage("Choose the facility that sends the stock.");
        RuleFor(x => x.ToFacilityId).GreaterThan(0).When(x => x.ToFacilityId.HasValue);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one product.")
            .Must(l => l.Count <= StockTransfers.MaxLines).WithMessage("At most 100 products per transfer.")
            .Must(l => l.Select(x => x.ProductId).Distinct().Count() == l.Count).WithMessage("Each product may appear only once.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductId).GreaterThan(0);
            l.RuleFor(x => x.Quantity).InclusiveBetween(1, 100_000).WithMessage("Enter a quantity greater than zero.");
        });
    }
}

public sealed class RequestStockTransferCommandHandler : IRequestHandler<RequestStockTransferCommand, StockTransferDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public RequestStockTransferCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    public async Task<StockTransferDto> Handle(RequestStockTransferCommand r, CancellationToken ct)
    {
        var toId = r.ToFacilityId ?? _facility.ActiveFacilityId
                   ?? throw new InvalidOperationException(Tr.T("Choose the facility that receives the stock (top bar)."));
        if (toId == r.FromFacilityId) throw new InvalidOperationException(Tr.T("The sending and receiving facilities must differ."));
        var facilities = await HospitalFacilities.Of(_db, _user).Where(f => f.Id == toId || f.Id == r.FromFacilityId)
            .Select(f => new { f.Id, f.HospitalId }).ToListAsync(ct);
        if (facilities.Count != 2 || facilities[0].HospitalId != facilities[1].HospitalId)
            throw new InvalidOperationException(Tr.T("The chosen facility does not belong to this hospital."));

        var productIds = r.Lines.Select(l => l.ProductId).ToList();
        var active = await _db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id) && p.IsActive).CountAsync(ct);
        if (active != productIds.Count) throw new InvalidOperationException(Tr.T("A product was not found or is inactive."));

        var t = new StockTransfer
        {
            HospitalId = facilities[0].HospitalId, Number = "TR-PENDING", FromFacilityId = r.FromFacilityId, ToFacilityId = toId,
            RequestedAt = _clock.UtcNow, RequestedByName = _user.UserName, RequestNote = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            Lines = r.Lines.Select(l => new StockTransferLine { ProductId = l.ProductId, QuantityRequested = l.Quantity }).ToList()
        };
        _db.StockTransfers.Add(t);
        await _db.SaveChangesAsync(ct);
        t.Number = $"TR-{TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, _clock.LocalTimeZone).Year}-{t.Id:D5}";
        await _db.SaveChangesAsync(ct);
        return await StockTransfers.LoadAsync(_db, t.Id, _facility.ActiveFacilityId, ct);
    }
}

// ───────────────────────────── ship ─────────────────────────────

public sealed record ShipLineInput(int LineId, int Quantity);

/// <summary>
/// The sending facility ships: for each line it takes the quantity (all that was asked, or less) from its own batches,
/// earliest expiry first, never expired ones.
/// </summary>
public sealed record ShipStockTransferCommand(int Id, IReadOnlyList<ShipLineInput>? Quantities) : IRequest<StockTransferDto>;

public sealed class ShipStockTransferCommandValidator : AbstractValidator<ShipStockTransferCommand>
{
    public ShipStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleForEach(x => x.Quantities).ChildRules(l =>
        {
            l.RuleFor(x => x.LineId).GreaterThan(0);
            l.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0);
        });
    }
}

public sealed class ShipStockTransferCommandHandler : IRequestHandler<ShipStockTransferCommand, StockTransferDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public ShipStockTransferCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    public async Task<StockTransferDto> Handle(ShipStockTransferCommand r, CancellationToken ct)
    {
        var t = await StockTransfers.GetAsync(_db, r.Id, ct);
        if (t.Status != StockTransferStatus.Requested) throw new InvalidOperationException(Tr.T("Only a requested transfer can be shipped."));
        if (_facility.ActiveFacilityId is int f && f != t.FromFacilityId)
            throw new InvalidOperationException(Tr.T("Only the sending facility ships this transfer; switch to it in the top bar."));

        var wanted = r.Quantities?.ToDictionary(x => x.LineId, x => x.Quantity) ?? [];
        if (wanted.Keys.Any(id => t.Lines.All(l => l.Id != id))) throw new InvalidOperationException(Tr.T("A line does not belong to this transfer."));

        var today = _clock.UtcNow.Date;
        var toName = await StockTransfers.FacilityNameAsync(_db, t.ToFacilityId, ct);
        var movements = new List<StockMovement>();
        foreach (var line in t.Lines)
        {
            var qty = wanted.TryGetValue(line.Id, out var w) ? w : line.QuantityRequested;
            if (qty > line.QuantityRequested) throw new InvalidOperationException(Tr.T("You cannot ship more than was requested."));
            line.QuantityShipped = qty;
            if (qty == 0) continue;

            var batches = await _db.StockBatches
                .Where(b => b.FacilityId == t.FromFacilityId && b.ProductId == line.ProductId && b.QuantityOnHand > 0)
                .Where(b => b.ExpiryDate == null || b.ExpiryDate >= today)
                .OrderBy(b => b.ExpiryDate ?? DateTime.MaxValue).ThenBy(b => b.Id)
                .ToListAsync(ct);
            var available = batches.Sum(b => b.QuantityOnHand);
            if (available < qty)
            {
                var name = await _db.Products.AsNoTracking().Where(p => p.Id == line.ProductId).Select(p => p.Name).FirstAsync(ct);
                throw new InvalidOperationException(Tr.F("Only {0} of {1} in stock; ship less or nothing of it.", available, name));
            }
            var remaining = qty;
            foreach (var b in batches)
            {
                if (remaining == 0) break;
                var take = Math.Min(remaining, b.QuantityOnHand);
                b.QuantityOnHand -= take;
                remaining -= take;
                line.Picks.Add(new StockTransferPick { SourceBatchId = b.Id, BatchNumber = b.BatchNumber, ExpiryDate = b.ExpiryDate, UnitCost = b.UnitCost, Quantity = take });
                movements.Add(new StockMovement
                {
                    FacilityId = t.FromFacilityId, ProductId = line.ProductId, StockBatchId = b.Id, Type = StockMovementType.TransferOut,
                    Quantity = take, MovementDate = _clock.UtcNow, Reason = Tr.F("Transfer {0} to {1}", t.Number, toName)
                });
            }
        }
        if (t.Lines.All(l => l.QuantityShipped == 0)) throw new InvalidOperationException(Tr.T("Nothing to ship: every quantity is zero. Cancel the transfer instead."));

        _db.StockMovements.AddRange(movements);
        t.Status = StockTransferStatus.Shipped;
        t.ShippedAt = _clock.UtcNow;
        t.ShippedByName = _user.UserName;
        await _db.SaveChangesAsync(ct);
        return await StockTransfers.LoadAsync(_db, t.Id, _facility.ActiveFacilityId, ct);
    }
}

// ───────────────────────────── receive ─────────────────────────────

/// <summary>The receiving facility confirms the arrival: every shipped batch goes onto its shelves with the same number, expiry and cost.</summary>
public sealed record ReceiveStockTransferCommand(int Id, string? Note) : IRequest<StockTransferDto>;

public sealed class ReceiveStockTransferCommandValidator : AbstractValidator<ReceiveStockTransferCommand>
{
    public ReceiveStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class ReceiveStockTransferCommandHandler : IRequestHandler<ReceiveStockTransferCommand, StockTransferDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public ReceiveStockTransferCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    public async Task<StockTransferDto> Handle(ReceiveStockTransferCommand r, CancellationToken ct)
    {
        var t = await StockTransfers.GetAsync(_db, r.Id, ct);
        if (t.Status != StockTransferStatus.Shipped) throw new InvalidOperationException(Tr.T("Only a shipped transfer can be received."));
        if (_facility.ActiveFacilityId is int f && f != t.ToFacilityId)
            throw new InvalidOperationException(Tr.T("Only the receiving facility confirms this transfer; switch to it in the top bar."));

        var fromName = await StockTransfers.FacilityNameAsync(_db, t.FromFacilityId, ct);
        var created = new List<(StockTransferPick Pick, StockBatch Batch)>();
        foreach (var line in t.Lines)
        foreach (var pick in line.Picks)
        {
            var batch = _db.StockBatches.Local.FirstOrDefault(b => b.FacilityId == t.ToFacilityId && b.ProductId == line.ProductId &&
                            b.BatchNumber == pick.BatchNumber && b.ExpiryDate == pick.ExpiryDate && b.UnitCost == pick.UnitCost)
                        ?? await _db.StockBatches.FirstOrDefaultAsync(b => b.FacilityId == t.ToFacilityId && b.ProductId == line.ProductId &&
                            b.BatchNumber == pick.BatchNumber && b.ExpiryDate == pick.ExpiryDate && b.UnitCost == pick.UnitCost, ct);
            if (batch is null)
            {
                batch = new StockBatch
                {
                    FacilityId = t.ToFacilityId, ProductId = line.ProductId, BatchNumber = pick.BatchNumber,
                    ExpiryDate = pick.ExpiryDate, UnitCost = pick.UnitCost, QuantityOnHand = 0
                };
                _db.StockBatches.Add(batch);
            }
            batch.QuantityOnHand += pick.Quantity;
            created.Add((pick, batch));
        }
        await _db.SaveChangesAsync(ct);   // new batches get their ids

        foreach (var (pick, batch) in created)
        {
            pick.DestinationBatchId = batch.Id;
            _db.StockMovements.Add(new StockMovement
            {
                FacilityId = t.ToFacilityId, ProductId = batch.ProductId, StockBatchId = batch.Id, Type = StockMovementType.TransferIn,
                Quantity = pick.Quantity, MovementDate = _clock.UtcNow, Reason = Tr.F("Transfer {0} from {1}", t.Number, fromName)
            });
        }
        t.Status = StockTransferStatus.Received;
        t.ReceivedAt = _clock.UtcNow;
        t.ReceivedByName = _user.UserName;
        t.ReceiveNote = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await _db.SaveChangesAsync(ct);
        return await StockTransfers.LoadAsync(_db, t.Id, _facility.ActiveFacilityId, ct);
    }
}

// ───────────────────────────── cancel ─────────────────────────────

/// <summary>Cancels a transfer that has not arrived. A shipped one puts its batches back on the sender's shelves.</summary>
public sealed record CancelStockTransferCommand(int Id, string Reason) : IRequest<StockTransferDto>;

public sealed class CancelStockTransferCommandValidator : AbstractValidator<CancelStockTransferCommand>
{
    public CancelStockTransferCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Write why the transfer is cancelled.").MaximumLength(500);
    }
}

public sealed class CancelStockTransferCommandHandler : IRequestHandler<CancelStockTransferCommand, StockTransferDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public CancelStockTransferCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    public async Task<StockTransferDto> Handle(CancelStockTransferCommand r, CancellationToken ct)
    {
        var t = await StockTransfers.GetAsync(_db, r.Id, ct);
        if (t.Status is StockTransferStatus.Received or StockTransferStatus.Cancelled)
            throw new InvalidOperationException(Tr.T("A received or cancelled transfer cannot be cancelled."));

        if (t.Status == StockTransferStatus.Shipped)
        {
            var ids = t.Lines.SelectMany(l => l.Picks).Select(p => p.SourceBatchId).Distinct().ToList();
            var batches = await _db.StockBatches.IgnoreQueryFilters().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
            foreach (var line in t.Lines)
            foreach (var pick in line.Picks)
            {
                var b = batches[pick.SourceBatchId];
                if (b.IsDeleted) b.IsDeleted = false;
                b.QuantityOnHand += pick.Quantity;
                _db.StockMovements.Add(new StockMovement
                {
                    FacilityId = t.FromFacilityId, ProductId = line.ProductId, StockBatchId = b.Id, Type = StockMovementType.TransferIn,
                    Quantity = pick.Quantity, MovementDate = _clock.UtcNow, Reason = Tr.F("Transfer {0} cancelled: back on the shelf", t.Number)
                });
            }
        }
        t.Status = StockTransferStatus.Cancelled;
        t.CancelledAt = _clock.UtcNow;
        t.CancelledByName = _user.UserName;
        t.CancelReason = r.Reason.Trim();
        await _db.SaveChangesAsync(ct);
        return await StockTransfers.LoadAsync(_db, t.Id, _facility.ActiveFacilityId, ct);
    }
}
