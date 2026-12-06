using HrmsH.Domain.Common;

namespace HrmsH.Domain.Identity;

/// <summary>
/// A signed-in session. Its key travels in the JWT ("sid"); revoking the row ends the session
/// before the token expires (sign out, "sign out everywhere", password change, an administrator).
/// </summary>
public class UserSession : BaseEntity
{
    public int UserId { get; set; }
    public int? HospitalId { get; set; }
    public string SessionKey { get; set; } = default!;
    public DateTime ExpiresAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
}

public enum LoginFailure
{
    UnknownUser = 0,
    WrongPassword = 1,
    LockedOut = 2,
    TwoFactorFailed = 3
}

/// <summary>One sign-in attempt, kept for the security log (who, when, from where, why it failed).</summary>
public class LoginAttempt : BaseEntity
{
    public int? UserId { get; set; }
    public int? HospitalId { get; set; }
    /// <summary>The e-mail as typed (an unknown address is kept too, to spot guessing).</summary>
    public string Email { get; set; } = default!;
    public bool Succeeded { get; set; }
    public LoginFailure? Failure { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTime At { get; set; }
}
