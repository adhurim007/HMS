using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Models;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.CashRegister;

// ---------- Current shift of the signed-in user ----------

public sealed record GetCurrentCashRegisterSessionQuery : IRequest<CashRegisterSessionDto?>;

public sealed class GetCurrentCashRegisterSessionQueryHandler
    : IRequestHandler<GetCurrentCashRegisterSessionQuery, CashRegisterSessionDto?>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public GetCurrentCashRegisterSessionQueryHandler(IHrmsDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<CashRegisterSessionDto?> Handle(GetCurrentCashRegisterSessionQuery request, CancellationToken ct)
    {
        var id = await CashRegisterCalculator.FindOpenSessionIdAsync(_db, _currentUser.UserId, ct);
        if (id is null)
            return null;

        var session = await _db.CashRegisterSessions.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        return await CashRegisterCalculator.BuildDtoAsync(_db, session, includePayments: true, ct);
    }
}

// ---------- One shift with details ----------

public sealed record GetCashRegisterSessionByIdQuery(int Id) : IRequest<CashRegisterSessionDto>;

public sealed class GetCashRegisterSessionByIdQueryHandler
    : IRequestHandler<GetCashRegisterSessionByIdQuery, CashRegisterSessionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityAccessService _facilityAccess;

    public GetCashRegisterSessionByIdQueryHandler(
        IHrmsDbContext db, ICurrentUserService currentUser, IFacilityAccessService facilityAccess)
    {
        _db = db;
        _currentUser = currentUser;
        _facilityAccess = facilityAccess;
    }

    public async Task<CashRegisterSessionDto> Handle(GetCashRegisterSessionByIdQuery request, CancellationToken ct)
    {
        var session = await _db.CashRegisterSessions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.Id, ct)
            ?? throw new NotFoundException("Cash register shift not found.");

        var ownShift = session.OpenedByUserId == _currentUser.UserId;
        if (!ownShift && CashRegisterCalculator.OwnShiftsOnly(_currentUser))
            throw new ForbiddenAccessException("You do not have access to this shift.");
        if (!ownShift && session.FacilityId is int fid && !await _facilityAccess.CanAccessFacilityAsync(fid, ct))
            throw new ForbiddenAccessException("You do not have access to this shift.");

        return await CashRegisterCalculator.BuildDtoAsync(_db, session, includePayments: true, ct);
    }
}

// ---------- History ----------

public sealed record GetCashRegisterSessionsQuery(
    DateTime? From,
    DateTime? To,
    CashRegisterSessionStatus? Status,
    bool OnlyMine,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedResult<CashRegisterSessionDto>>;

public sealed class GetCashRegisterSessionsQueryHandler
    : IRequestHandler<GetCashRegisterSessionsQuery, PagedResult<CashRegisterSessionDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityContextService _facility;

    public GetCashRegisterSessionsQueryHandler(
        IHrmsDbContext db, ICurrentUserService currentUser, IFacilityContextService facility)
    {
        _db = db;
        _currentUser = currentUser;
        _facility = facility;
    }

    public async Task<PagedResult<CashRegisterSessionDto>> Handle(GetCashRegisterSessionsQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = _db.CashRegisterSessions.AsNoTracking();

        if (request.OnlyMine || CashRegisterCalculator.OwnShiftsOnly(_currentUser))
            query = query.Where(x => x.OpenedByUserId == _currentUser.UserId);
        if (_facility.ActiveFacilityId is int facilityId)
            query = query.Where(x => x.FacilityId == facilityId);
        if (request.Status.HasValue)
            query = query.Where(x => x.Status == request.Status.Value);
        if (request.From.HasValue)
            query = query.Where(x => x.OpenedAt >= request.From.Value);
        if (request.To.HasValue)
        {
            var toExclusive = request.To.Value.Date.AddDays(1);
            query = query.Where(x => x.OpenedAt < toExclusive);
        }

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(x => x.OpenedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                Session = x,
                Total = x.Payments.Sum(p => (decimal?)p.Amount) ?? 0m,
                Cash = x.Payments
                    .Where(p => p.Method == null || p.Method == "" || p.Method == CashRegisterCalculator.CashMethod)
                    .Sum(p => (decimal?)p.Amount) ?? 0m,
                Count = x.Payments.Count(),
                PaidOut = _db.Expenses.Where(e => e.CashRegisterSessionId == x.Id).Sum(e => (decimal?)e.Amount) ?? 0m
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new CashRegisterSessionDto
        {
            Id = r.Session.Id,
            FacilityId = r.Session.FacilityId,
            Status = r.Session.Status,
            OpenedByUserId = r.Session.OpenedByUserId,
            OpenedByName = r.Session.OpenedByName,
            OpenedAt = DateTime.SpecifyKind(r.Session.OpenedAt, DateTimeKind.Utc),
            OpeningBalance = r.Session.OpeningBalance,
            OpeningNotes = r.Session.OpeningNotes,
            ClosedByName = r.Session.ClosedByName,
            ClosedAt = r.Session.ClosedAt is DateTime closedAt ? DateTime.SpecifyKind(closedAt, DateTimeKind.Utc) : null,
            CountedCash = r.Session.CountedCash,
            ClosingNotes = r.Session.ClosingNotes,
            TotalCollected = r.Session.TotalCollected ?? r.Total,
            CashCollected = r.Cash,
            CashPaidOut = r.PaidOut,
            ExpectedCash = r.Session.ExpectedCash ?? r.Session.OpeningBalance + r.Cash - r.PaidOut,
            Difference = r.Session.Difference,
            PaymentsCount = r.Count
        }).ToList();

        return new PagedResult<CashRegisterSessionDto> { Items = items, TotalCount = total };
    }
}
