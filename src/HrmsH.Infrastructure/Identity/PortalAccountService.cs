using HrmsH.Application.Portal;
using HrmsH.Domain.Identity;
using HrmsH.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Infrastructure.Identity;

/// <summary>Patient-portal accounts on ASP.NET Identity (same DbContext, so it joins the command transaction).</summary>
public sealed class PortalAccountService : IPortalAccountService
{
    private readonly UserManager<ApplicationUser> _users;

    public PortalAccountService(UserManager<ApplicationUser> users) => _users = users;

    public async Task<PortalAccountInfo?> FindByPatientAsync(int patientId, CancellationToken ct = default)
    {
        var u = await _users.Users.AsNoTracking().FirstOrDefaultAsync(x => x.PatientId == patientId, ct);
        return u is null ? null : new PortalAccountInfo(u.Id, u.Email ?? u.UserName ?? "", u.LockoutEnd is DateTimeOffset end && end > DateTimeOffset.UtcNow.AddYears(50));
    }

    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
        await _users.FindByEmailAsync(email.Trim()) is not null;

    public async Task<int> CreateAsync(string email, string password, int patientId, int? hospitalId, CancellationToken ct = default)
    {
        var user = new ApplicationUser { UserName = email, Email = email, PatientId = patientId, HospitalId = hospitalId, LockoutEnabled = true };
        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
            throw new InvalidOperationException(string.Join(" ", created.Errors.Select(e => e.Description)));
        var inRole = await _users.AddToRoleAsync(user, SystemRoles.Patient);
        if (!inRole.Succeeded)
            throw new InvalidOperationException(string.Join(" ", inRole.Errors.Select(e => e.Description)));
        return user.Id;
    }

    public async Task DisableAsync(int patientId, CancellationToken ct = default)
    {
        var u = await _users.Users.FirstOrDefaultAsync(x => x.PatientId == patientId, ct);
        if (u is null) return;
        await _users.SetLockoutEnabledAsync(u, true);
        await _users.SetLockoutEndDateAsync(u, DateTimeOffset.MaxValue);
        await _users.UpdateSecurityStampAsync(u);
    }

    public async Task RelinkAsync(int fromPatientId, int toPatientId, CancellationToken ct = default)
    {
        var u = await _users.Users.FirstOrDefaultAsync(x => x.PatientId == fromPatientId, ct);
        if (u is null) return;
        u.PatientId = toPatientId;
        var result = await _users.UpdateAsync(u);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await _users.UpdateSecurityStampAsync(u);
    }
}
