using HrmsH.Application.Abstractions;
using HrmsH.Application.Organization.Hospitals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace HrmsH.Infrastructure.Identity;

/// <summary>Switched-off modules of one hospital, read once and kept for five minutes (or until the super administrator changes them).</summary>
public sealed class HospitalModuleStore : IHospitalModuleStore
{
    private readonly IHrmsDbContext _db;
    private readonly IMemoryCache _cache;
    public HospitalModuleStore(IHrmsDbContext db, IMemoryCache cache) { _db = db; _cache = cache; }

    private static string CacheKey(int hospitalId) => $"hospital-modules:{hospitalId}";

    public async Task<IReadOnlySet<string>> GetDisabledAsync(int hospitalId, CancellationToken ct = default)
    {
        if (_cache.TryGetValue(CacheKey(hospitalId), out IReadOnlySet<string>? cached) && cached is not null) return cached;
        var value = await _db.Hospitals.AsNoTracking().Where(h => h.Id == hospitalId).Select(h => h.DisabledModules).FirstOrDefaultAsync(ct);
        var set = HospitalModules.Parse(value);
        _cache.Set(CacheKey(hospitalId), set, TimeSpan.FromMinutes(5));
        return set;
    }

    public void Invalidate(int hospitalId) => _cache.Remove(CacheKey(hospitalId));
}
