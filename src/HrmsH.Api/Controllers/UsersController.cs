using HrmsH.Api.Models;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using HrmsH.Infrastructure.Persistence;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
public sealed class UsersController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICurrentUserService _currentUser;
    private readonly HrmsDbContext _dbContext;

    public UsersController(UserManager<ApplicationUser> userManager, ICurrentUserService currentUser, HrmsDbContext dbContext)
    {
        _userManager = userManager;
        _currentUser = currentUser;
        _dbContext = dbContext;
    }

    [HttpGet]
    public async Task<ActionResult<PagedApiResponse<UserListDto>>> GetList(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null)
    {
        var query = _userManager.Users.AsQueryable();
        if (!_currentUser.IsSuperAdmin && _currentUser.HospitalId is int hospitalId)
        {
            query = query.Where(u => u.HospitalId == hospitalId);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                (u.UserName != null && u.UserName.ToLower().Contains(term)));
        }

        var total = await query.CountAsync();
        var users = await query
            .OrderBy(u => u.Email)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = new List<UserListDto>();
        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            items.Add(new UserListDto
            {
                Id = user.Id,
                Email = user.Email ?? user.UserName ?? user.Id.ToString(),
                Roles = roles.ToList(),
                LockoutEnd = user.LockoutEnd?.UtcDateTime,
                HospitalId = user.HospitalId,
                FacilityId = user.FacilityId,
                HospitalName = user.HospitalId is int userHospitalId
                    ? await _dbContext.Hospitals.AsNoTracking().Where(h => h.Id == userHospitalId).Select(h => h.Name).FirstOrDefaultAsync()
                    : null,
                FacilityName = user.FacilityId is int facilityId
                    ? await _dbContext.Facilities.AsNoTracking().Where(f => f.Id == facilityId).Select(f => f.Name).FirstOrDefaultAsync()
                    : null
            });
        }

        return Ok(new PagedApiResponse<UserListDto>
        {
            Success = true,
            Items = items,
            TotalCount = total
        });
    }

    [HttpPost("{id:int}/reset-password")]
    public async Task<ActionResult<ApiResponse<object>>> ResetPassword(
        [FromRoute] int id,
        [FromBody] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword))
            return BadRequest(ApiResponse<object>.Fail("New password is required."));

        var user = await FindManageableAsync(id);
        if (user is null)
            return NotFound(ApiResponse<object>.Fail("User not found."));

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!result.Succeeded)
            return BadRequest(ApiResponse<object>.Fail("Failed to reset password.", result.Errors));

        // The new password is given to the person; the old sessions and any lockout end.
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        await HrmsH.Application.Identity.AccountSessions.RevokeAllAsync(_dbContext, user.Id, null, _currentUser.UserName,
            DateTime.UtcNow, HttpContext.RequestAborted);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Lifts a lockout after too many wrong passwords.</summary>
    [HttpPost("{id:int}/unlock")]
    public async Task<ActionResult<ApiResponse<object>>> Unlock([FromRoute] int id)
    {
        var user = await FindManageableAsync(id);
        if (user is null)
            return NotFound(ApiResponse<object>.Fail("User not found."));
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>
    /// A user this administrator may manage: of the same hospital (unless SuperAdmin); only the SuperAdmin manages
    /// SuperAdmin and HospitalAdmin accounts. Others are answered as not found.
    /// </summary>
    private async Task<ApplicationUser?> FindManageableAsync(int id)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user is null || _currentUser.IsSuperAdmin) return user;
        if (user.HospitalId != _currentUser.HospitalId) return null;
        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains(SystemRoles.SuperAdmin) || roles.Contains(SystemRoles.HospitalAdmin)) return null;
        return user;
    }
}

public sealed class UserListDto
{
    public int Id { get; init; }
    public required string Email { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();
    public DateTime? LockoutEnd { get; init; }
    public int? HospitalId { get; init; }
    public string? HospitalName { get; init; }
    public int? FacilityId { get; init; }
    public string? FacilityName { get; init; }
}

public sealed class ResetPasswordRequest
{
    public required string NewPassword { get; init; }
}
