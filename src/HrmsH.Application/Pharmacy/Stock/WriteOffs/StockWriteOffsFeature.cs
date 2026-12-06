using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Pharmacy;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Stock.WriteOffs;

// ───────────────────────────── expiring stock ─────────────────────────────

public sealed record ExpiringBatchDto(int StockBatchId, int ProductId, string ProductCode, string ProductName, string? Unit,
    int? FacilityId, string? BatchNumber, DateTime? ExpiryDate, int QuantityOnHand, decimal? UnitCost, decimal Value, int DaysLeft, bool Expired);

public sealed record ExpiringStockDto(IReadOnlyList<ExpiringBatchDto> Batches, decimal ExpiredValue, decimal ExpiringValue);

/// <summary>Batches on the shelves that are expired or expire within <paramref name="Days"/> days, earliest first.</summary>
public sealed record GetExpiringStockQuery(int Days = 90) : IRequest<ExpiringStockDto>;

public sealed class GetExpiringStockQueryValidator : AbstractValidator<GetExpiringStockQuery>
{
    public GetExpiringStockQueryValidator() => RuleFor(x => x.Days).InclusiveBetween(0, 730);
}

public sealed class GetExpiringStockQueryHandler : IRequestHandler<GetExpiringStockQuery, ExpiringStockDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public GetExpiringStockQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock) { _db = db; _facility = facility; _clock = clock; }

    public async Task<ExpiringStockDto> Handle(GetExpiringStockQuery r, CancellationToken ct)
    {
        var today = _clock.UtcNow.Date;
        var limit = today.AddDays(r.Days);
        var rows = await _db.StockBatches.AsNoTracking().ForFacility(_facility.ActiveFacilityId)
            .Where(b => b.QuantityOnHand > 0 && b.ExpiryDate != null && b.ExpiryDate <= limit)
            .OrderBy(b => b.ExpiryDate).ThenBy(b => b.Product.Name)
            .Select(b => new { b.Id, b.ProductId, b.Product.Code, b.Product.Name, b.Product.Unit, b.FacilityId, b.BatchNumber, b.ExpiryDate, b.QuantityOnHand, b.UnitCost })
            .Take(1000)
            .ToListAsync(ct);
        var list = rows.Select(b =>
        {
            var value = Math.Round((b.UnitCost ?? 0m) * b.QuantityOnHand, 2);
            var days = (int)(b.ExpiryDate!.Value.Date - today).TotalDays;
            // A batch is usable through its expiry date.
            return new ExpiringBatchDto(b.Id, b.ProductId, b.Code, b.Name, b.Unit, b.FacilityId, b.BatchNumber, b.ExpiryDate, b.QuantityOnHand, b.UnitCost,
                value, days, days < 0);
        }).ToList();
        return new ExpiringStockDto(list, list.Where(x => x.Expired).Sum(x => x.Value), list.Where(x => !x.Expired).Sum(x => x.Value));
    }
}

// ───────────────────────────── documents ─────────────────────────────

public sealed record StockWriteOffLineDto(int ProductId, string ProductName, int StockBatchId, string? BatchNumber, DateTime? ExpiryDate,
    int Quantity, decimal UnitCost, decimal Value);

public sealed record StockWriteOffDto(int Id, string Number, StockWriteOffKind Kind, int? FacilityId, int? SupplierId, string? SupplierName,
    string? SupplierReference, string Reason, DateTime PostedAt, string? PostedByName, decimal TotalValue, IReadOnlyList<StockWriteOffLineDto> Lines);

public sealed record StockWriteOffKindTotalDto(StockWriteOffKind Kind, int Count, decimal Value);

public sealed record StockWriteOffListDto(IReadOnlyList<StockWriteOffDto> Items, IReadOnlyList<StockWriteOffKindTotalDto> Totals, decimal TotalValue);

internal static class StockWriteOffData
{
    public static IQueryable<StockWriteOffDto> Project(IQueryable<StockWriteOff> q) => q.Select(w => new StockWriteOffDto(
        w.Id, w.Number, w.Kind, w.FacilityId, w.SupplierId, w.SupplierName, w.SupplierReference, w.Reason, w.PostedAt, w.PostedByName, w.TotalValue,
        w.Lines.OrderBy(l => l.Id).Select(l => new StockWriteOffLineDto(l.ProductId, l.Product.Name, l.StockBatchId, l.BatchNumber, l.ExpiryDate,
            l.Quantity, l.UnitCost, l.Value)).ToList()));
}

public sealed record GetStockWriteOffsQuery(DateTime? From = null, DateTime? To = null, StockWriteOffKind? Kind = null) : IRequest<StockWriteOffListDto>;

public sealed class GetStockWriteOffsQueryValidator : AbstractValidator<GetStockWriteOffsQuery>
{
    public GetStockWriteOffsQueryValidator()
    {
        RuleFor(x => x.Kind).IsInEnum().When(x => x.Kind.HasValue);
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("The end date cannot be before the start date.");
    }
}

public sealed class GetStockWriteOffsQueryHandler : IRequestHandler<GetStockWriteOffsQuery, StockWriteOffListDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public GetStockWriteOffsQueryHandler(IHrmsDbContext db, IFacilityContextService facility, IDateTime clock) { _db = db; _facility = facility; _clock = clock; }

    public async Task<StockWriteOffListDto> Handle(GetStockWriteOffsQuery r, CancellationToken ct)
    {
        var tz = _clock.LocalTimeZone;
        var q = _db.StockWriteOffs.AsNoTracking();
        if (_facility.ActiveFacilityId is int f) q = q.Where(w => w.FacilityId == null || w.FacilityId == f);
        if (r.From is DateTime from) { var u = LocalDayStartUtc(from, tz); q = q.Where(w => w.PostedAt >= u); }
        if (r.To is DateTime to) { var u = LocalDayStartUtc(to, tz).AddDays(1); q = q.Where(w => w.PostedAt < u); }
        if (r.Kind is StockWriteOffKind k) q = q.Where(w => w.Kind == k);

        var totals = await q.GroupBy(w => w.Kind).Select(g => new StockWriteOffKindTotalDto(g.Key, g.Count(), g.Sum(w => w.TotalValue))).ToListAsync(ct);
        var items = await StockWriteOffData.Project(q.OrderByDescending(w => w.PostedAt).ThenByDescending(w => w.Id).Take(200)).ToListAsync(ct);
        return new StockWriteOffListDto(items, totals.OrderBy(t => t.Kind).ToList(), totals.Sum(t => t.Value));
    }

    private static DateTime LocalDayStartUtc(DateTime day, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.Date, DateTimeKind.Unspecified), tz);
}

// ───────────────────────────── post ─────────────────────────────

public sealed record WriteOffLineInput(int StockBatchId, int Quantity);

/// <summary>
/// Takes stock off the shelves without a sale: a return to the supplier, or a write-off of expired, damaged or otherwise unusable stock.
/// Every line is a batch of the active facility; the value is quantity × the batch's unit cost.
/// </summary>
public sealed record CreateStockWriteOffCommand(StockWriteOffKind Kind, string Reason, IReadOnlyList<WriteOffLineInput> Lines,
    int? SupplierId = null, string? SupplierReference = null) : IRequest<StockWriteOffDto>;

public sealed class CreateStockWriteOffCommandValidator : AbstractValidator<CreateStockWriteOffCommand>
{
    public CreateStockWriteOffCommandValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Write the reason.").MaximumLength(500);
        RuleFor(x => x.SupplierId).NotNull().WithMessage("Choose the supplier the goods go back to.").When(x => x.Kind == StockWriteOffKind.SupplierReturn);
        RuleFor(x => x.SupplierId).GreaterThan(0).When(x => x.SupplierId.HasValue);
        RuleFor(x => x.SupplierReference).MaximumLength(100);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one batch.")
            .Must(l => l.Count <= 200).WithMessage("At most 200 batches per document.")
            .Must(l => l.Select(x => x.StockBatchId).Distinct().Count() == l.Count).WithMessage("Each batch may appear only once.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.StockBatchId).GreaterThan(0);
            l.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("Enter a quantity greater than zero.");
        });
    }
}

public sealed class CreateStockWriteOffCommandHandler : IRequestHandler<CreateStockWriteOffCommand, StockWriteOffDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;
    public CreateStockWriteOffCommandHandler(IHrmsDbContext db, ICurrentUserService user, IFacilityContextService facility, IDateTime clock)
    { _db = db; _user = user; _facility = facility; _clock = clock; }

    public async Task<StockWriteOffDto> Handle(CreateStockWriteOffCommand r, CancellationToken ct)
    {
        var ids = r.Lines.Select(l => l.StockBatchId).ToList();
        var batches = await _db.StockBatches.Include(b => b.Product).Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        if (batches.Count != ids.Count) throw new NotFoundException(Tr.T("Stock batch not found."));
        if (batches.Values.Any(b => !StockScope.Visible(b, _facility.ActiveFacilityId)))
            throw new InvalidOperationException(Tr.T("This batch belongs to another facility."));
        var facilities = batches.Values.Select(b => b.FacilityId).Distinct().ToList();
        if (facilities.Count > 1) throw new InvalidOperationException(Tr.T("All batches of one document must be in the same facility."));
        var facilityId = facilities[0] ?? _facility.ActiveFacilityId;

        var hospitalId = facilityId is int fid
            ? await _db.Facilities.AsNoTracking().Where(f => f.Id == fid).Select(f => (int?)f.HospitalId).FirstOrDefaultAsync(ct)
            : _user.HospitalId;
        if (hospitalId is null) throw new InvalidOperationException(Tr.T("Choose a hospital first."));

        string? supplierName = null;
        if (r.SupplierId is int sid)
            supplierName = await _db.Suppliers.AsNoTracking().Where(s => s.Id == sid).Select(s => s.Name).FirstOrDefaultAsync(ct)
                           ?? throw new NotFoundException(Tr.T("Supplier not found."));

        var today = _clock.UtcNow.Date;
        var now = _clock.UtcNow;
        var doc = new StockWriteOff
        {
            HospitalId = hospitalId.Value, FacilityId = facilityId, Number = "SH-PENDING", Kind = r.Kind,
            SupplierId = r.SupplierId, SupplierName = supplierName,
            SupplierReference = string.IsNullOrWhiteSpace(r.SupplierReference) ? null : r.SupplierReference.Trim(),
            Reason = r.Reason.Trim(), PostedAt = now, PostedByName = _user.UserName
        };
        var type = r.Kind == StockWriteOffKind.SupplierReturn ? StockMovementType.SupplierReturn : StockMovementType.WriteOff;
        foreach (var input in r.Lines)
        {
            var b = batches[input.StockBatchId];
            if (input.Quantity > b.QuantityOnHand)
                throw new InvalidOperationException(Tr.F("Only {0} of {1} in batch {2}.", b.QuantityOnHand, b.Product.Name, b.BatchNumber ?? "—"));
            if (r.Kind == StockWriteOffKind.Expired && (b.ExpiryDate is null || b.ExpiryDate.Value.Date >= today))
                throw new InvalidOperationException(Tr.F("Batch {0} of {1} has not expired; choose another reason.", b.BatchNumber ?? "—", b.Product.Name));

            var cost = b.UnitCost ?? 0m;
            b.QuantityOnHand -= input.Quantity;
            doc.Lines.Add(new StockWriteOffLine
            {
                ProductId = b.ProductId, StockBatchId = b.Id, BatchNumber = b.BatchNumber, ExpiryDate = b.ExpiryDate,
                Quantity = input.Quantity, UnitCost = cost, Value = Math.Round(cost * input.Quantity, 2)
            });
        }
        doc.TotalValue = doc.Lines.Sum(l => l.Value);
        _db.StockWriteOffs.Add(doc);
        await _db.SaveChangesAsync(ct);

        var prefix = r.Kind == StockWriteOffKind.SupplierReturn ? "KF" : "SH";
        doc.Number = $"{prefix}-{TimeZoneInfo.ConvertTimeFromUtc(now, _clock.LocalTimeZone).Year}-{doc.Id:D5}";
        foreach (var l in doc.Lines)
            _db.StockMovements.Add(new StockMovement
            {
                FacilityId = facilityId, ProductId = l.ProductId, StockBatchId = l.StockBatchId, Type = type, Quantity = l.Quantity, MovementDate = now,
                Reason = $"{doc.Number} – {doc.Reason}"
            });
        await _db.SaveChangesAsync(ct);
        return await StockWriteOffData.Project(_db.StockWriteOffs.AsNoTracking().Where(w => w.Id == doc.Id)).SingleAsync(ct);
    }
}
