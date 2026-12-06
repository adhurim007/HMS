using HrmsH.Api.Models;
using HrmsH.Application.Abstractions;
using HrmsH.Api.Auth;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Identity;
using HrmsH.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class ProfileController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTime _clock;
    private readonly IConfiguration _configuration;

    public ProfileController(
        UserManager<ApplicationUser> userManager,
        IHrmsDbContext db,
        ICurrentUserService currentUser,
        IDateTime clock,
        IConfiguration configuration)
    {
        _userManager = userManager;
        _db = db;
        _currentUser = currentUser;
        _clock = clock;
        _configuration = configuration;
    }

    public sealed class ProfileDto
    {
        public int Id { get; init; }
        public required string Email { get; init; }
        public string? FullName { get; init; }
        public string? Phone { get; init; }
    }

    public sealed class UpdateProfileRequest
    {
        public string? Email { get; init; }
        public string? FullName { get; init; }
        public string? Phone { get; init; }
    }

    public sealed class ChangePasswordRequest
    {
        public required string CurrentPassword { get; init; }
        public required string NewPassword { get; init; }
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Get()
    {
        if (_currentUser.UserId is not int userId)
        {
            return Unauthorized(ApiResponse<ProfileDto>.Fail("Not authenticated."));
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return NotFound(ApiResponse<ProfileDto>.Fail("User not found."));
        }

        var staff = await _db.StaffMembers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId);

        var dto = new ProfileDto
        {
            Id = user.Id,
            Email = user.Email ?? user.UserName ?? string.Empty,
            FullName = staff?.FullName,
            Phone = staff?.Phone
        };

        return Ok(ApiResponse<ProfileDto>.Ok(dto));
    }

    [HttpPut]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Update([FromBody] UpdateProfileRequest request)
    {
        if (_currentUser.UserId is not int userId)
        {
            return Unauthorized(ApiResponse<ProfileDto>.Fail("Not authenticated."));
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return NotFound(ApiResponse<ProfileDto>.Fail("User not found."));
        }

        if (!string.IsNullOrWhiteSpace(request.Email) &&
            !string.Equals(request.Email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            user.Email = request.Email;
            user.UserName = request.Email;
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return BadRequest(ApiResponse<ProfileDto>.Fail("Failed to update email.", updateResult.Errors));
            }
        }

        var staff = await _db.StaffMembers
            .FirstOrDefaultAsync(s => s.UserId == userId);

        if (staff is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.FullName))
            {
                staff.FullName = request.FullName.Trim();
            }

            if (request.Phone is not null)
            {
                staff.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
            }

            await _db.SaveChangesAsync();
        }

        var dto = new ProfileDto
        {
            Id = user.Id,
            Email = user.Email ?? user.UserName ?? string.Empty,
            FullName = staff?.FullName,
            Phone = staff?.Phone
        };

        return Ok(ApiResponse<ProfileDto>.Ok(dto));
    }

    [HttpPost("change-password")]
    public async Task<ActionResult<ApiResponse<object>>> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (_currentUser.UserId is not int userId)
        {
            return Unauthorized(ApiResponse<object>.Fail("Not authenticated."));
        }

        if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
            string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return BadRequest(ApiResponse<object>.Fail("Both current and new password are required."));
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return NotFound(ApiResponse<object>.Fail("User not found."));
        }

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return BadRequest(ApiResponse<object>.Fail("Failed to change password.", result.Errors));
        }

        // Other devices signed in with the old password are signed out; this one stays.
        await AccountSessions.RevokeAllAsync(_db, userId, User.FindFirst(SessionValidator.ClaimType)?.Value, "password change", _clock.UtcNow, HttpContext.RequestAborted);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    // ───────────── two-step sign-in (authenticator app) ─────────────

    public sealed record TwoFactorStatusDto(bool Enabled, int RecoveryCodesLeft);
    public sealed record TwoFactorSetupDto(string SharedKey, string AuthenticatorUri);
    public sealed record TwoFactorCodeRequest(string Code);
    public sealed record PasswordRequest(string Password);
    public sealed record RecoveryCodesDto(IReadOnlyList<string> Codes);

    [HttpGet("two-factor")]
    public async Task<ActionResult<ApiResponse<TwoFactorStatusDto>>> TwoFactorStatus()
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized(ApiResponse<TwoFactorStatusDto>.Fail("Not authenticated."));
        return Ok(ApiResponse<TwoFactorStatusDto>.Ok(new TwoFactorStatusDto(
            await _userManager.GetTwoFactorEnabledAsync(user), await _userManager.CountRecoveryCodesAsync(user))));
    }

    /// <summary>Creates a new secret for the authenticator app (replacing an unconfirmed one); two-step sign-in starts only after enable.</summary>
    [HttpPost("two-factor/setup")]
    public async Task<ActionResult<ApiResponse<TwoFactorSetupDto>>> TwoFactorSetup()
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized(ApiResponse<TwoFactorSetupDto>.Fail("Not authenticated."));
        if (await _userManager.GetTwoFactorEnabledAsync(user))
            return BadRequest(ApiResponse<TwoFactorSetupDto>.Fail("Two-step sign-in is already on; turn it off first to set up a new app."));

        await _userManager.ResetAuthenticatorKeyAsync(user);
        var key = await _userManager.GetAuthenticatorKeyAsync(user) ?? "";
        var issuer = Uri.EscapeDataString(_configuration["App:Name"] is { Length: > 0 } n ? n : "HRMS-H");
        var account = Uri.EscapeDataString(user.Email ?? user.UserName ?? user.Id.ToString());
        var uri = $"otpauth://totp/{issuer}:{account}?secret={key}&issuer={issuer}&digits=6";
        var grouped = string.Join(' ', Enumerable.Range(0, (key.Length + 3) / 4).Select(i => key.Substring(i * 4, Math.Min(4, key.Length - i * 4))));
        return Ok(ApiResponse<TwoFactorSetupDto>.Ok(new TwoFactorSetupDto(grouped, uri)));
    }

    /// <summary>Confirms the app with a code from it, turns two-step sign-in on and returns ten one-time recovery codes.</summary>
    [HttpPost("two-factor/enable")]
    public async Task<ActionResult<ApiResponse<RecoveryCodesDto>>> TwoFactorEnable([FromBody] TwoFactorCodeRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized(ApiResponse<RecoveryCodesDto>.Fail("Not authenticated."));
        if (string.IsNullOrEmpty(await _userManager.GetAuthenticatorKeyAsync(user)))
            return BadRequest(ApiResponse<RecoveryCodesDto>.Fail("Start the setup first."));
        var code = (request.Code ?? "").Replace(" ", "").Trim();
        if (!await _userManager.VerifyTwoFactorTokenAsync(user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code))
            return BadRequest(ApiResponse<RecoveryCodesDto>.Fail("The verification code is not valid."));

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
        return Ok(ApiResponse<RecoveryCodesDto>.Ok(new RecoveryCodesDto(codes.ToList())));
    }

    [HttpPost("two-factor/disable")]
    public async Task<ActionResult<ApiResponse<object>>> TwoFactorDisable([FromBody] PasswordRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized(ApiResponse<object>.Fail("Not authenticated."));
        if (!await _userManager.CheckPasswordAsync(user, request.Password ?? ""))
            return BadRequest(ApiResponse<object>.Fail("The password is not correct."));
        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>New recovery codes; the old ones stop working.</summary>
    [HttpPost("two-factor/recovery-codes")]
    public async Task<ActionResult<ApiResponse<RecoveryCodesDto>>> NewRecoveryCodes([FromBody] PasswordRequest request)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized(ApiResponse<RecoveryCodesDto>.Fail("Not authenticated."));
        if (!await _userManager.GetTwoFactorEnabledAsync(user))
            return BadRequest(ApiResponse<RecoveryCodesDto>.Fail("Two-step sign-in is off."));
        if (!await _userManager.CheckPasswordAsync(user, request.Password ?? ""))
            return BadRequest(ApiResponse<RecoveryCodesDto>.Fail("The password is not correct."));
        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
        return Ok(ApiResponse<RecoveryCodesDto>.Ok(new RecoveryCodesDto(codes.ToList())));
    }

    private async Task<ApplicationUser?> CurrentUserAsync() =>
        _currentUser.UserId is int id ? await _userManager.FindByIdAsync(id.ToString()) : null;
}

