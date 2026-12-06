using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace HrmsH.Api.Auth;

/// <summary>Checks the session key of a token, with a short cache so not every request reads the database.</summary>
public sealed class SessionValidator
{
    public const string ClaimType = "session_id";   // not "sid", which inbound claim mapping renames
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    private readonly IMemoryCache _cache;

    public SessionValidator(IHrmsDbContext db, IDateTime clock, IMemoryCache cache) { _db = db; _clock = clock; _cache = cache; }

    public async Task<bool> IsActiveAsync(string key, CancellationToken ct)
    {
        if (_cache.TryGetValue(CacheKey(key), out bool active)) return active;
        active = await AccountSessions.TouchAsync(_db, key, _clock.UtcNow, ct);
        _cache.Set(CacheKey(key), active, CacheFor);
        return active;
    }

    /// <summary>Called after revoking, so this server stops accepting the session at once.</summary>
    public void Forget(string key) => _cache.Remove(CacheKey(key));

    private static string CacheKey(string key) => "session:" + key;
}
