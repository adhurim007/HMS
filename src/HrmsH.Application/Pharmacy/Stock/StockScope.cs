using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Pharmacy;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Pharmacy.Stock;

/// <summary>
/// Stock per facility. With a facility chosen in the top bar, only its batches (and unassigned legacy ones) are counted, sold and listed;
/// with "all facilities" every batch of the hospital is.
/// </summary>
public static class StockScope
{
    public static IQueryable<StockBatch> ForFacility(this IQueryable<StockBatch> q, int? facilityId) =>
        facilityId is int f ? q.Where(b => b.FacilityId == f || b.FacilityId == null) : q;

    public static bool Visible(StockBatch b, int? facilityId) => facilityId is not int f || b.FacilityId == null || b.FacilityId == f;

    /// <summary>
    /// Facility that receives new stock: the one asked for, else the active one, else the hospital's only facility.
    /// A hospital with several facilities must say which; a hospital without facilities keeps unassigned stock.
    /// </summary>
    public static async Task<int?> ReceivingFacilityAsync(IHrmsDbContext db, ICurrentUserService user, int? requested, int? active, CancellationToken ct)
    {
        var facilities = db.Facilities.AsNoTracking().Where(f => user.IsSuperAdmin && user.HospitalId == null || f.HospitalId == user.HospitalId);
        if ((requested ?? active) is int chosen)
        {
            if (!await facilities.AnyAsync(f => f.Id == chosen, ct))
                throw new InvalidOperationException(Tr.T("The chosen facility does not belong to this hospital."));
            return chosen;
        }
        var ids = await facilities.Select(f => f.Id).Take(2).ToListAsync(ct);
        return ids.Count switch
        {
            0 => null,
            1 => ids[0],
            _ => throw new InvalidOperationException(Tr.T("Choose the facility that receives the stock (top bar)."))
        };
    }
}
