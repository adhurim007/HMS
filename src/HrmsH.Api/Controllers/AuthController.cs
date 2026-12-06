using HrmsH.Api.Auth;
using HrmsH.Api.Models;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Identity;
using HrmsH.Domain.Identity;
using HrmsH.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController : ControllerBase
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly JwtTokenService _tokenService;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ICurrentUserService _currentUser;
    private readonly HrmsDbContext _dbContext;
    private readonly IDateTime _clock;
    private readonly IConfiguration _configuration;

    public AuthController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        JwtTokenService tokenService,
        RoleManager<ApplicationRole> roleManager,
        ICurrentUserService currentUser,
        HrmsDbContext dbContext,
        IDateTime clock,
        IConfiguration configuration)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _tokenService = tokenService;
        _roleManager = roleManager;
        _currentUser = currentUser;
        _dbContext = dbContext;
        _clock = clock;
        _configuration = configuration;
    }

    /// <summary>Code: the six digits of the authenticator app, or a recovery code, when two-step sign-in is on.</summary>
    public sealed record LoginRequest(string Email, string Password, string? Code = null);
    /// <summary>Without a token and with RequiresTwoFactor the password was right and the code is still needed.</summary>
    public sealed record LoginResponse(string? Token, bool RequiresTwoFactor = false);
    public sealed record ForgotPasswordRequest(string Email);
    public sealed record ResetPasswordWithTokenRequest(string Email, string Token, string NewPassword);
    public sealed record CreateUserRequest(string Email, string Password, string Role, int? HospitalId, int? FacilityId);
    public sealed record CreateUserResponse(int Id, string Email);

    [HttpPost("login")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<LoginResponse>>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var agent = Request.Headers.UserAgent.ToString();
        var now = _clock.UtcNow;
        var email = request.Email ?? "";

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            await AccountSessions.RecordAttemptAsync(_dbContext, email, null, null, LoginFailure.UnknownUser, ip, agent, now, ct);
            return Unauthorized(ApiResponse<LoginResponse>.Fail("Invalid credentials."));
        }

        var result = await _signInManager.CheckPasswordSignInAsync(user, request.Password ?? "", lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            await AccountSessions.RecordAttemptAsync(_dbContext, email, user.Id, user.HospitalId, LoginFailure.LockedOut, ip, agent, now, ct);
            return Unauthorized(ApiResponse<LoginResponse>.Fail("Account is temporarily locked. Try again later."));
        }
        if (!result.Succeeded)
        {
            await AccountSessions.RecordAttemptAsync(_dbContext, email, user.Id, user.HospitalId, LoginFailure.WrongPassword, ip, agent, now, ct);
            return Unauthorized(ApiResponse<LoginResponse>.Fail("Invalid credentials."));
        }

        // Two-step sign-in: the password alone is not enough; a wrong code counts towards the lockout like a wrong password.
        if (await _userManager.GetTwoFactorEnabledAsync(user))
        {
            var code = (request.Code ?? "").Replace(" ", "").Replace("-", "").Trim();
            if (code.Length == 0)
                return Ok(ApiResponse<LoginResponse>.Ok(new LoginResponse(null, RequiresTwoFactor: true)));

            var valid = code.Length == 6 && code.All(char.IsDigit)
                ? await _userManager.VerifyTwoFactorTokenAsync(user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code)
                : (await _userManager.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded;
            if (!valid)
            {
                await _userManager.AccessFailedAsync(user);
                await AccountSessions.RecordAttemptAsync(_dbContext, email, user.Id, user.HospitalId, LoginFailure.TwoFactorFailed, ip, agent, now, ct);
                return Unauthorized(ApiResponse<LoginResponse>.Fail(await _userManager.IsLockedOutAsync(user)
                    ? "Account is temporarily locked. Try again later."
                    : "The verification code is not valid."));
            }
            await _userManager.ResetAccessFailedCountAsync(user);
        }

        var expires = now.Add(_tokenService.Lifetime);
        var sessionKey = await AccountSessions.StartAsync(_dbContext, user.Id, user.HospitalId, ip, agent, now, expires, ct);
        await AccountSessions.RecordAttemptAsync(_dbContext, email, user.Id, user.HospitalId, null, ip, agent, now, ct);
        var token = await _tokenService.CreateTokenAsync(user, sessionKey, expires);
        return Ok(ApiResponse<LoginResponse>.Ok(new LoginResponse(token)));
    }

    /// <summary>Ends the current session; the token stops working at once.</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> Logout([FromServices] SessionValidator sessions, CancellationToken ct)
    {
        var sid = User.FindFirst(SessionValidator.ClaimType)?.Value;
        if (sid is not null)
        {
            await AccountSessions.RevokeAsync(_dbContext, sid, _currentUser.UserName, _clock.UtcNow, ct);
            sessions.Forget(sid);
        }
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>
    /// E-mails a reset link when the address belongs to an account. The answer is the same either way,
    /// so the form cannot be used to find out which addresses have accounts.
    /// </summary>
    [HttpPost("forgot-password")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<object>>> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken ct)
    {
        var user = string.IsNullOrWhiteSpace(request.Email) ? null : await _userManager.FindByEmailAsync(request.Email.Trim());
        if (user?.Email is { Length: > 0 } address)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var link = $"{FrontendUrl()}/auth/reset-password?email={Uri.EscapeDataString(address)}&token={Uri.EscapeDataString(token)}";
            _dbContext.OutboundMessages.Add(new HrmsH.Domain.Messaging.OutboundMessage
            {
                Channel = HrmsH.Domain.Messaging.MessageChannel.Email,
                Recipient = address,
                Subject = "Rivendosja e fjalëkalimit",
                Body = "Përshëndetje,\n\nPër të vendosur një fjalëkalim të ri hapni këtë lidhje (vlen 2 orë):\n" + link +
                       "\n\nNëse nuk e keni kërkuar ju, injorojeni këtë mesazh; fjalëkalimi juaj nuk ndryshon.",
                Kind = "PasswordReset",
                RelatedId = user.Id,
            });
            await _dbContext.SaveChangesAsync(ct);
        }
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    /// <summary>Sets a new password with the e-mailed token; every open session of the account is ended.</summary>
    [HttpPost("reset-password")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
    public async Task<ActionResult<ApiResponse<object>>> ResetPassword([FromBody] ResetPasswordWithTokenRequest request, CancellationToken ct)
    {
        var user = string.IsNullOrWhiteSpace(request.Email) ? null : await _userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || string.IsNullOrWhiteSpace(request.Token))
            return BadRequest(ApiResponse<object>.Fail("The reset link is not valid or has expired."));

        var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword ?? "");
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == "InvalidToken")
                ? BadRequest(ApiResponse<object>.Fail("The reset link is not valid or has expired."))
                : BadRequest(ApiResponse<object>.Fail("Failed to reset password.", result.Errors));
        }
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        await AccountSessions.RevokeAllAsync(_dbContext, user.Id, null, "password reset", _clock.UtcNow, ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    private string FrontendUrl()
    {
        var configured = _configuration["App:FrontendUrl"];
        if (string.IsNullOrWhiteSpace(configured))
            configured = _configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()?.FirstOrDefault() ?? "http://localhost:4200";
        return configured.TrimEnd('/');
    }

    [HttpPost("create-user")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager")]
    public async Task<ActionResult<ApiResponse<CreateUserResponse>>> CreateUser([FromBody] CreateUserRequest request)
    {
        var existing = await _userManager.FindByEmailAsync(request.Email);
        if (existing is not null)
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Email is already registered."));
        }

        // Patient accounts are created only through a portal invitation, linked to their patient record.
        if (string.Equals(request.Role, SystemRoles.Patient, StringComparison.OrdinalIgnoreCase))
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Patient accounts are created from the patient card (portal invitation)."));

        var roleExists = await _roleManager.RoleExistsAsync(request.Role);
        if (!roleExists)
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Role does not exist."));
        }

        if (!_currentUser.IsSuperAdmin &&
            (string.Equals(request.Role, SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(request.Role, SystemRoles.HospitalAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Only super admin can create admin roles."));
        }

        int? resolvedHospitalId = _currentUser.IsSuperAdmin ? request.HospitalId : _currentUser.HospitalId;
        int? resolvedFacilityId = request.FacilityId;

        if (resolvedFacilityId is int facilityId)
        {
            var facilityHospitalId = await _dbContext.Facilities
                .AsNoTracking()
                .Where(f => f.Id == facilityId)
                .Select(f => (int?)f.HospitalId)
                .FirstOrDefaultAsync();
            if (facilityHospitalId is null)
            {
                return BadRequest(ApiResponse<CreateUserResponse>.Fail("Facility not found."));
            }

            if (resolvedHospitalId is null)
            {
                resolvedHospitalId = facilityHospitalId;
            }
            else if (resolvedHospitalId != facilityHospitalId)
            {
                return BadRequest(ApiResponse<CreateUserResponse>.Fail("Facility does not belong to selected hospital."));
            }
        }

        var user = new ApplicationUser
        {
            UserName = request.Email,
            Email = request.Email,
            HospitalId = resolvedHospitalId,
            FacilityId = resolvedFacilityId
        };

        if (!_currentUser.IsSuperAdmin && user.HospitalId is null)
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Hospital scope is required."));
        }
        if (_currentUser.IsSuperAdmin &&
            !string.Equals(request.Role, SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase) &&
            user.HospitalId is null)
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("HospitalId is required for non-super-admin users."));
        }

        var createResult = await _userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Failed to create user.", createResult.Errors));
        }

        var roleResult = await _userManager.AddToRoleAsync(user, request.Role);
        if (!roleResult.Succeeded)
        {
            return BadRequest(ApiResponse<CreateUserResponse>.Fail("Failed to assign role.", roleResult.Errors));
        }

        var dto = new CreateUserResponse(user.Id, user.Email ?? request.Email);
        return Ok(ApiResponse<CreateUserResponse>.Ok(dto));
    }
}

