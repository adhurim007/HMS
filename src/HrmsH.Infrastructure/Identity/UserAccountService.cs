using HrmsH.Application.Staff.Doctors;
using HrmsH.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace HrmsH.Infrastructure.Identity;

/// <summary>ASP.NET Identity behind <see cref="IUserAccountService"/>. Uses the request's DbContext, so it joins the command transaction.</summary>
public sealed class UserAccountService : IUserAccountService
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly RoleManager<ApplicationRole> _roles;

    public UserAccountService(UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles)
    {
        _users = users;
        _roles = roles;
    }

    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
        await _users.FindByEmailAsync(email.Trim()) is not null;

    public async Task<int> CreateAsync(string email, string password, int? hospitalId, string role, CancellationToken ct = default)
    {
        if (!await _roles.RoleExistsAsync(role))
            throw new InvalidOperationException($"Role '{role}' does not exist.");

        var user = new ApplicationUser { UserName = email.Trim(), Email = email.Trim(), HospitalId = hospitalId };
        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
            throw new InvalidOperationException("Failed to create account: " + string.Join(" ", created.Errors.Select(e => e.Description)));

        var inRole = await _users.AddToRoleAsync(user, role);
        if (!inRole.Succeeded)
            throw new InvalidOperationException($"Failed to assign the {role} role: " + string.Join(" ", inRole.Errors.Select(e => e.Description)));
        return user.Id;
    }
}
