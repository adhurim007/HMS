using FluentValidation;
using HrmsH.Application.Common.Validation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.CashRegister;

// ---------- Open ----------

public sealed record OpenCashRegisterSessionCommand(decimal OpeningBalance, string? Notes)
    : IRequest<CashRegisterSessionDto>;

public sealed class OpenCashRegisterSessionCommandValidator : AbstractValidator<OpenCashRegisterSessionCommand>
{
    public OpenCashRegisterSessionCommandValidator()
    {
        RuleFor(x => x.OpeningBalance).ValidMoney();
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class OpenCashRegisterSessionCommandHandler
    : IRequestHandler<OpenCashRegisterSessionCommand, CashRegisterSessionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFacilityContextService _facility;
    private readonly IDateTime _clock;

    public OpenCashRegisterSessionCommandHandler(
        IHrmsDbContext db, ICurrentUserService currentUser, IFacilityContextService facility, IDateTime clock)
    {
        _db = db;
        _currentUser = currentUser;
        _facility = facility;
        _clock = clock;
    }

    public async Task<CashRegisterSessionDto> Handle(OpenCashRegisterSessionCommand request, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? throw new ForbiddenAccessException("A signed-in user is required.");

        if (await CashRegisterCalculator.FindOpenSessionIdAsync(_db, userId, ct) is not null)
            throw new InvalidOperationException("You already have an open cash register shift. Close it first.");

        var session = new CashRegisterSession
        {
            FacilityId = _facility.ActiveFacilityId,
            OpenedByUserId = userId,
            OpenedByName = _currentUser.UserName ?? $"User {userId}",
            OpenedAt = _clock.UtcNow,
            OpeningBalance = request.OpeningBalance,
            OpeningNotes = request.Notes?.Trim(),
            Status = CashRegisterSessionStatus.Open
        };

        _db.CashRegisterSessions.Add(session);
        await _db.SaveChangesAsync(ct);

        return await CashRegisterCalculator.BuildDtoAsync(_db, session, includePayments: true, ct);
    }
}

// ---------- Close ----------

public sealed record CloseCashRegisterSessionCommand(int SessionId, decimal CountedCash, string? Notes)
    : IRequest<CashRegisterSessionDto>;

public sealed class CloseCashRegisterSessionCommandValidator : AbstractValidator<CloseCashRegisterSessionCommand>
{
    public CloseCashRegisterSessionCommandValidator()
    {
        RuleFor(x => x.SessionId).GreaterThan(0);
        RuleFor(x => x.CountedCash).ValidMoney();
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class CloseCashRegisterSessionCommandHandler
    : IRequestHandler<CloseCashRegisterSessionCommand, CashRegisterSessionDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTime _clock;

    public CloseCashRegisterSessionCommandHandler(IHrmsDbContext db, ICurrentUserService currentUser, IDateTime clock)
    {
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<CashRegisterSessionDto> Handle(CloseCashRegisterSessionCommand request, CancellationToken ct)
    {
        var session = await _db.CashRegisterSessions.FirstOrDefaultAsync(x => x.Id == request.SessionId, ct)
            ?? throw new NotFoundException("Cash register shift not found.");

        if (session.Status == CashRegisterSessionStatus.Closed)
            throw new InvalidOperationException("This shift is already closed.");

        var isSupervisor = _currentUser.IsSuperAdmin || _currentUser.IsHospitalAdmin;
        if (session.OpenedByUserId != _currentUser.UserId && !isSupervisor)
            throw new ForbiddenAccessException("Only the cashier who opened the shift (or an admin) can close it.");

        var totals = await CashRegisterCalculator.BuildDtoAsync(_db, session, includePayments: false, ct);

        if (request.CountedCash != totals.ExpectedCash && string.IsNullOrWhiteSpace(request.Notes))
            throw new InvalidOperationException("The counted cash differs from the expected amount; write why in the notes.");

        session.Status = CashRegisterSessionStatus.Closed;
        session.ClosedAt = _clock.UtcNow;
        session.ClosedByUserId = _currentUser.UserId;
        session.ClosedByName = _currentUser.UserName;
        session.CountedCash = request.CountedCash;
        session.ExpectedCash = totals.ExpectedCash;
        session.TotalCollected = totals.TotalCollected;
        session.Difference = request.CountedCash - totals.ExpectedCash;
        session.ClosingNotes = request.Notes?.Trim();

        await _db.SaveChangesAsync(ct);

        return await CashRegisterCalculator.BuildDtoAsync(_db, session, includePayments: true, ct);
    }
}
