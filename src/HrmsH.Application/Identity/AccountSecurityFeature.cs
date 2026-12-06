using System.Security.Cryptography;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Identity;

// ───────────────────────────── sessions and the login log ─────────────────────────────

/// <summary>Session rows and the login log. Used by sign-in, sign-out, password changes and the token check.</summary>
public static class AccountSessions
{
    public static string Clip(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max];

    public static async Task<string> StartAsync(IHrmsDbContext db, int userId, int? hospitalId, string? ip, string? userAgent,
        DateTime nowUtc, DateTime expiresAtUtc, CancellationToken ct)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        db.UserSessions.Add(new UserSession
        {
            UserId = userId, HospitalId = hospitalId, SessionKey = key, ExpiresAt = expiresAtUtc, LastSeenAt = nowUtc,
            IpAddress = NullIfEmpty(Clip(ip, 64)), UserAgent = NullIfEmpty(Clip(userAgent, 300))
        });
        await db.SaveChangesAsync(ct);
        return key;
    }

    public static async Task RecordAttemptAsync(IHrmsDbContext db, string email, int? userId, int? hospitalId, LoginFailure? failure,
        string? ip, string? userAgent, DateTime nowUtc, CancellationToken ct)
    {
        db.LoginAttempts.Add(new LoginAttempt
        {
            Email = Clip(email?.Trim(), 256), UserId = userId, HospitalId = hospitalId, Succeeded = failure is null, Failure = failure,
            IpAddress = NullIfEmpty(Clip(ip, 64)), UserAgent = NullIfEmpty(Clip(userAgent, 300)), At = nowUtc
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Active = not revoked and not expired. Moves LastSeenAt forward at most every five minutes.</summary>
    public static async Task<bool> TouchAsync(IHrmsDbContext db, string key, DateTime nowUtc, CancellationToken ct)
    {
        var s = await db.UserSessions.FirstOrDefaultAsync(x => x.SessionKey == key, ct);
        if (s is null || s.RevokedAt is not null || s.ExpiresAt <= nowUtc) return false;
        if (nowUtc - s.LastSeenAt > TimeSpan.FromMinutes(5))
        {
            s.LastSeenAt = nowUtc;
            await db.SaveChangesAsync(ct);
        }
        return true;
    }

    public static async Task<int> RevokeAllAsync(IHrmsDbContext db, int userId, string? exceptKey, string? by, DateTime nowUtc, CancellationToken ct)
    {
        var open = await db.UserSessions
            .Where(x => x.UserId == userId && x.RevokedAt == null && x.ExpiresAt > nowUtc && x.SessionKey != exceptKey)
            .ToListAsync(ct);
        foreach (var s in open) { s.RevokedAt = nowUtc; s.RevokedBy = by; }
        if (open.Count > 0) await db.SaveChangesAsync(ct);
        return open.Count;
    }

    public static async Task RevokeAsync(IHrmsDbContext db, string key, string? by, DateTime nowUtc, CancellationToken ct)
    {
        var s = await db.UserSessions.FirstOrDefaultAsync(x => x.SessionKey == key && x.RevokedAt == null, ct);
        if (s is null) return;
        s.RevokedAt = nowUtc;
        s.RevokedBy = by;
        await db.SaveChangesAsync(ct);
    }

    internal static bool IsAdmin(ICurrentUserService u) =>
        u.IsSuperAdmin || u.IsInRole(SystemRoles.HospitalAdmin) || u.IsInRole(SystemRoles.Manager);

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
}

public sealed record SessionDto(int Id, int UserId, DateTime CreatedAt, DateTime LastSeenAt, DateTime ExpiresAt, string? IpAddress, string? UserAgent,
    bool IsCurrent);

/// <summary>Active sessions of a user: one's own, or (administrators) of a user of their hospital.</summary>
public sealed record GetSessionsQuery(int? UserId, string? CurrentSessionKey) : IRequest<IReadOnlyList<SessionDto>>;

public sealed class GetSessionsQueryHandler : IRequestHandler<GetSessionsQuery, IReadOnlyList<SessionDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetSessionsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<IReadOnlyList<SessionDto>> Handle(GetSessionsQuery r, CancellationToken ct)
    {
        var me = _user.UserId ?? throw new ForbiddenAccessException(Tr.T("Not authenticated."));
        var userId = r.UserId ?? me;
        var q = _db.UserSessions.AsNoTracking().Where(x => x.UserId == userId && x.RevokedAt == null && x.ExpiresAt > _clock.UtcNow);
        if (userId != me)
        {
            if (!AccountSessions.IsAdmin(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
            if (!_user.IsSuperAdmin) q = q.Where(x => x.HospitalId == _user.HospitalId);
        }
        return await q.OrderByDescending(x => x.LastSeenAt)
            .Select(x => new SessionDto(x.Id, x.UserId, x.CreatedAt, x.LastSeenAt, x.ExpiresAt, x.IpAddress, x.UserAgent,
                r.CurrentSessionKey != null && x.SessionKey == r.CurrentSessionKey))
            .ToListAsync(ct);
    }
}

public sealed record RevokeSessionCommand(int Id) : IRequest;

public sealed class RevokeSessionCommandHandler : IRequestHandler<RevokeSessionCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public RevokeSessionCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task Handle(RevokeSessionCommand r, CancellationToken ct)
    {
        var me = _user.UserId ?? throw new ForbiddenAccessException(Tr.T("Not authenticated."));
        var s = await _db.UserSessions.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(Tr.T("Session not found."));
        if (s.UserId != me && !(AccountSessions.IsAdmin(_user) && (_user.IsSuperAdmin || s.HospitalId == _user.HospitalId)))
            throw new NotFoundException(Tr.T("Session not found."));
        if (s.RevokedAt is not null) return;
        s.RevokedAt = _clock.UtcNow;
        s.RevokedBy = _user.UserName;
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Ends every session of a user ("sign out everywhere"); one's own keeps the current session when asked.</summary>
public sealed record RevokeAllSessionsCommand(int? UserId, string? KeepSessionKey) : IRequest<int>;

public sealed class RevokeAllSessionsCommandHandler : IRequestHandler<RevokeAllSessionsCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public RevokeAllSessionsCommandHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<int> Handle(RevokeAllSessionsCommand r, CancellationToken ct)
    {
        var me = _user.UserId ?? throw new ForbiddenAccessException(Tr.T("Not authenticated."));
        var userId = r.UserId ?? me;
        if (userId != me)
        {
            if (!AccountSessions.IsAdmin(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
            // An administrator of a hospital reaches only sessions opened in that hospital.
            if (!_user.IsSuperAdmin)
            {
                var open = await _db.UserSessions
                    .Where(x => x.UserId == userId && x.HospitalId == _user.HospitalId && x.RevokedAt == null && x.ExpiresAt > _clock.UtcNow)
                    .ToListAsync(ct);
                foreach (var s in open) { s.RevokedAt = _clock.UtcNow; s.RevokedBy = _user.UserName; }
                await _db.SaveChangesAsync(ct);
                return open.Count;
            }
            return await AccountSessions.RevokeAllAsync(_db, userId, null, _user.UserName, _clock.UtcNow, ct);
        }
        return await AccountSessions.RevokeAllAsync(_db, me, r.KeepSessionKey, _user.UserName, _clock.UtcNow, ct);
    }
}

public sealed record LoginAttemptDto(int Id, int? UserId, string Email, bool Succeeded, LoginFailure? Failure, string? IpAddress, string? UserAgent, DateTime At);

/// <summary>The login log: one's own attempts, or (administrators) those of their hospital, including unknown addresses typed there.</summary>
public sealed record GetLoginAttemptsQuery(int? UserId = null, bool FailedOnly = false, int Days = 7, string? Search = null, bool Mine = false)
    : IRequest<IReadOnlyList<LoginAttemptDto>>;

public sealed class GetLoginAttemptsQueryHandler : IRequestHandler<GetLoginAttemptsQuery, IReadOnlyList<LoginAttemptDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetLoginAttemptsQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<IReadOnlyList<LoginAttemptDto>> Handle(GetLoginAttemptsQuery r, CancellationToken ct)
    {
        var me = _user.UserId ?? throw new ForbiddenAccessException(Tr.T("Not authenticated."));
        var since = _clock.UtcNow.AddDays(-Math.Clamp(r.Days, 1, 90));
        var q = _db.LoginAttempts.AsNoTracking().Where(x => x.At >= since);
        if (r.Mine || !AccountSessions.IsAdmin(_user))
            q = q.Where(x => x.UserId == me);
        else
        {
            // Unknown addresses carry no hospital; only the SuperAdmin sees them.
            if (!_user.IsSuperAdmin) q = q.Where(x => x.HospitalId == _user.HospitalId);
            if (r.UserId is int u) q = q.Where(x => x.UserId == u);
        }
        if (r.FailedOnly) q = q.Where(x => !x.Succeeded);
        if (!string.IsNullOrWhiteSpace(r.Search)) { var term = r.Search.Trim(); q = q.Where(x => x.Email.Contains(term) || (x.IpAddress != null && x.IpAddress.Contains(term))); }
        return await q.OrderByDescending(x => x.At).Take(300)
            .Select(x => new LoginAttemptDto(x.Id, x.UserId, x.Email, x.Succeeded, x.Failure, x.IpAddress, x.UserAgent, x.At))
            .ToListAsync(ct);
    }
}

public sealed record SecurityOverviewDto(int FailedLast24h, int SuccessfulLast24h, int ActiveSessions, int DistinctFailedAddresses,
    IReadOnlyList<SuspiciousAccountDto> Suspicious);

public sealed record SuspiciousAccountDto(string Email, int? UserId, int Failures, DateTime LastAt);

/// <summary>Numbers for the administrators' security page; accounts with three or more failures in a day are listed.</summary>
public sealed record GetSecurityOverviewQuery : IRequest<SecurityOverviewDto>;

public sealed class GetSecurityOverviewQueryHandler : IRequestHandler<GetSecurityOverviewQuery, SecurityOverviewDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;
    public GetSecurityOverviewQueryHandler(IHrmsDbContext db, ICurrentUserService user, IDateTime clock) { _db = db; _user = user; _clock = clock; }

    public async Task<SecurityOverviewDto> Handle(GetSecurityOverviewQuery r, CancellationToken ct)
    {
        if (!AccountSessions.IsAdmin(_user)) throw new ForbiddenAccessException(Tr.T("Only managers and administrators can do this."));
        var now = _clock.UtcNow;
        var since = now.AddDays(-1);
        var attempts = _db.LoginAttempts.AsNoTracking().Where(x => x.At >= since);
        var sessions = _db.UserSessions.AsNoTracking().Where(x => x.RevokedAt == null && x.ExpiresAt > now);
        if (!_user.IsSuperAdmin)
        {
            attempts = attempts.Where(x => x.HospitalId == _user.HospitalId);
            sessions = sessions.Where(x => x.HospitalId == _user.HospitalId);
        }
        var failed = await attempts.Where(x => !x.Succeeded).Select(x => new { x.Email, x.UserId, x.IpAddress, x.At }).ToListAsync(ct);
        var suspicious = failed.GroupBy(x => x.Email.ToLowerInvariant())
            .Where(g => g.Count() >= 3)
            .Select(g => new SuspiciousAccountDto(g.First().Email, g.First().UserId, g.Count(), g.Max(x => x.At)))
            .OrderByDescending(x => x.Failures).Take(20).ToList();
        return new SecurityOverviewDto(failed.Count, await attempts.CountAsync(x => x.Succeeded, ct), await sessions.CountAsync(ct),
            failed.Select(x => x.IpAddress).Where(x => x != null).Distinct().Count(), suspicious);
    }
}
