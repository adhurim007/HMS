using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Identity;
using HrmsH.Domain.Identity;
using Xunit;

namespace HrmsH.Application.Tests;

public class AccountSecurityTests
{
    private static FakeCurrentUser User(int id, int hospital, string? role = null)
    {
        var u = new FakeCurrentUser { UserId = id, UserName = $"u{id}@test", HospitalId = hospital };
        if (role is not null) u.Roles.Add(role);
        return u;
    }

    [Fact]
    public async Task Sessions_expire_are_revoked_and_sign_out_everywhere_keeps_the_current_one()
    {
        using var t = new TestDb();
        var now = t.Clock.UtcNow;
        var a = await AccountSessions.StartAsync(t.Db, 7, 1, "10.0.0.1", "Chrome", now, now.AddHours(8), default);
        var b = await AccountSessions.StartAsync(t.Db, 7, 1, "10.0.0.2", "Firefox", now, now.AddHours(8), default);
        var c = await AccountSessions.StartAsync(t.Db, 7, 1, null, null, now, now.AddHours(8), default);
        Assert.Equal(32, a.Length);
        Assert.True(await AccountSessions.TouchAsync(t.Db, a, now.AddMinutes(10), default));
        Assert.Equal(now.AddMinutes(10), t.Db.UserSessions.Single(s => s.SessionKey == a).LastSeenAt);
        Assert.False(await AccountSessions.TouchAsync(t.Db, a, now.AddHours(9), default));   // expired
        Assert.False(await AccountSessions.TouchAsync(t.Db, "unknown", now, default));

        var me = User(7, 1);
        var mine = await new GetSessionsQueryHandler(t.Db, me, t.Clock).Handle(new GetSessionsQuery(null, b), default);
        Assert.Equal(3, mine.Count);
        Assert.True(mine.Single(s => s.IpAddress == "10.0.0.2").IsCurrent);

        Assert.Equal(2, await new RevokeAllSessionsCommandHandler(t.Db, me, t.Clock).Handle(new RevokeAllSessionsCommand(null, b), default));
        Assert.False(await AccountSessions.TouchAsync(t.Db, a, now, default));
        Assert.False(await AccountSessions.TouchAsync(t.Db, c, now, default));
        Assert.True(await AccountSessions.TouchAsync(t.Db, b, now, default));

        // Someone else cannot see or end these sessions; an administrator of another hospital neither.
        var other = User(8, 1);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetSessionsQueryHandler(t.Db, other, t.Clock).Handle(new GetSessionsQuery(7, null), default));
        var bId = t.Db.UserSessions.Single(s => s.SessionKey == b).Id;
        await Assert.ThrowsAsync<NotFoundException>(() => new RevokeSessionCommandHandler(t.Db, other, t.Clock).Handle(new RevokeSessionCommand(bId), default));
        var foreignAdmin = User(9, 2, SystemRoles.HospitalAdmin);
        Assert.Empty(await new GetSessionsQueryHandler(t.Db, foreignAdmin, t.Clock).Handle(new GetSessionsQuery(7, null), default));
        Assert.Equal(0, await new RevokeAllSessionsCommandHandler(t.Db, foreignAdmin, t.Clock).Handle(new RevokeAllSessionsCommand(7, null), default));

        var admin = User(10, 1, SystemRoles.Manager);
        await new RevokeSessionCommandHandler(t.Db, admin, t.Clock).Handle(new RevokeSessionCommand(bId), default);
        Assert.False(await AccountSessions.TouchAsync(t.Db, b, now, default));
        Assert.Equal("u10@test", t.Db.UserSessions.Single(s => s.SessionKey == b).RevokedBy);
    }

    [Fact]
    public async Task The_login_log_is_scoped_and_repeated_failures_are_flagged()
    {
        using var t = new TestDb();
        var now = t.Clock.UtcNow;
        for (var i = 0; i < 3; i++)
            await AccountSessions.RecordAttemptAsync(t.Db, "Arta@test", 7, 1, LoginFailure.WrongPassword, "10.0.0.9", "x", now.AddMinutes(-i), default);
        await AccountSessions.RecordAttemptAsync(t.Db, "arta@test", 7, 1, null, "10.0.0.9", "x", now, default);
        await AccountSessions.RecordAttemptAsync(t.Db, "nobody@test", null, null, LoginFailure.UnknownUser, "10.0.0.66", "x", now, default);
        await AccountSessions.RecordAttemptAsync(t.Db, "other@test", 20, 2, LoginFailure.WrongPassword, "10.0.0.5", "x", now, default);
        await AccountSessions.RecordAttemptAsync(t.Db, "arta@test", 7, 1, LoginFailure.WrongPassword, null, null, now.AddDays(-10), default);   // too old

        var admin = User(10, 1, SystemRoles.HospitalAdmin);
        var log = await new GetLoginAttemptsQueryHandler(t.Db, admin, t.Clock).Handle(new GetLoginAttemptsQuery(), default);
        Assert.Equal(4, log.Count);   // own hospital only: neither the unknown address nor the other hospital
        Assert.Equal(3, (await new GetLoginAttemptsQueryHandler(t.Db, admin, t.Clock).Handle(new GetLoginAttemptsQuery(FailedOnly: true), default)).Count);

        // A plain user sees only their own attempts, whatever is asked.
        var arta = User(7, 1);
        Assert.Equal(4, (await new GetLoginAttemptsQueryHandler(t.Db, arta, t.Clock).Handle(new GetLoginAttemptsQuery(UserId: 20), default)).Count);

        var overview = await new GetSecurityOverviewQueryHandler(t.Db, admin, t.Clock).Handle(new GetSecurityOverviewQuery(), default);
        Assert.Equal(3, overview.FailedLast24h);
        Assert.Equal(1, overview.SuccessfulLast24h);
        var flagged = Assert.Single(overview.Suspicious);
        Assert.Equal(3, flagged.Failures);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetSecurityOverviewQueryHandler(t.Db, arta, t.Clock).Handle(new GetSecurityOverviewQuery(), default));

        var super = new FakeCurrentUser { UserId = 1, UserName = "super", IsSuperAdmin = true };
        Assert.Equal(6, (await new GetLoginAttemptsQueryHandler(t.Db, super, t.Clock).Handle(new GetLoginAttemptsQuery(), default)).Count);
    }
}
