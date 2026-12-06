using HrmsH.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace HrmsH.Api.Auth;

public sealed class JwtTokenService
{
    private readonly IConfiguration _configuration;
    private readonly UserManager<ApplicationUser> _userManager;

    public JwtTokenService(IConfiguration configuration, UserManager<ApplicationUser> userManager)
    {
        _configuration = configuration;
        _userManager = userManager;
    }

    /// <summary>How long a token (and its session) lives.</summary>
    public TimeSpan Lifetime => TimeSpan.FromMinutes(int.TryParse(_configuration["Jwt:ExpiryMinutes"], out var m) && m > 0 ? m : 480);

    public async Task<string> CreateTokenAsync(ApplicationUser user, string? sessionKey = null, DateTime? expiresAtUtc = null)
    {
        var jwt = _configuration.GetSection("Jwt");
        var key = jwt["Key"] ?? throw new InvalidOperationException("Jwt:Key missing.");
        var issuer = jwt["Issuer"];
        var audience = jwt["Audience"];

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName ?? user.Email ?? user.Id.ToString()),
            new(ClaimTypes.Email, user.Email ?? string.Empty)
        };

        var roles = await _userManager.GetRolesAsync(user);
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        if (user.HospitalId is int hospitalId)
        {
            claims.Add(new Claim("hospital_id", hospitalId.ToString()));
        }
        if (user.FacilityId is int facilityId)
        {
            claims.Add(new Claim("facility_id", facilityId.ToString()));
        }
        if (sessionKey is not null)
        {
            claims.Add(new Claim(SessionValidator.ClaimType, sessionKey));
        }
        if (user.PatientId is int patientId)
        {
            claims.Add(new Claim("patient_id", patientId.ToString()));
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAtUtc ?? DateTime.UtcNow.Add(Lifetime),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

