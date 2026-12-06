using HrmsH.Application.Abstractions;
using HrmsH.Application.Administration.Permissions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace HrmsH.Infrastructure.Identity;

/// <summary>Overrides of one hospital, read once and kept for five minutes (or until an administrator changes them).</summary>
public sealed class PermissionOverrideStore : IPermissionOverrideStore
{
    private readonly IHrmsDbContext _db;
    private readonly IMemoryCache _cache;

    public PermissionOverrideStore(IHrmsDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    private static string CacheKey(int hospitalId) => $"perm-overrides:{hospitalId}";

    public async Task<IReadOnlyDictionary<(string Role, string Permission), bool>> GetAsync(int hospitalId, CancellationToken ct = default)
    {
        if (_cache.TryGetValue(CacheKey(hospitalId), out IReadOnlyDictionary<(string, string), bool>? cached) && cached is not null)
            return cached;
        var rows = await _db.RolePermissionOverrides.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.HospitalId == hospitalId && !x.IsDeleted)
            .Select(x => new { x.Role, x.Permission, x.Granted })
            .ToListAsync(ct);
        IReadOnlyDictionary<(string, string), bool> map = rows.ToDictionary(x => (x.Role, x.Permission), x => x.Granted);
        _cache.Set(CacheKey(hospitalId), map, TimeSpan.FromMinutes(5));
        return map;
    }

    public void Invalidate(int hospitalId) => _cache.Remove(CacheKey(hospitalId));
}
