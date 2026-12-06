using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Portal;

/// <summary>Patient sign-in accounts (ASP.NET Identity lives in Infrastructure).</summary>
public interface IPortalAccountService
{
    Task<PortalAccountInfo?> FindByPatientAsync(int patientId, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    /// <summary>Creates a Patient-role account linked to the patient. Throws InvalidOperationException with Identity's reasons.</summary>
    Task<int> CreateAsync(string email, string password, int patientId, int? hospitalId, CancellationToken ct = default);

    /// <summary>Blocks sign-in for the patient's account (lockout without end).</summary>
    Task DisableAsync(int patientId, CancellationToken ct = default);

    /// <summary>Points the portal account of one patient record at another (used when duplicate records are merged).</summary>
    Task RelinkAsync(int fromPatientId, int toPatientId, CancellationToken ct = default);
}

public sealed record PortalAccountInfo(int UserId, string Email, bool IsDisabled);

/// <summary>Invitation codes: 8 characters without look-alikes (0/O, 1/I/L), shown as XXXX-XXXX; only a SHA-256 is stored.</summary>
public static class PortalCode
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public static string New()
    {
        Span<char> c = stackalloc char[8];
        for (var i = 0; i < c.Length; i++) c[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return $"{new string(c[..4])}-{new string(c[4..])}";
    }

    public static string Hash(string code)
    {
        var normalized = new string((code ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}

// ───────────────────────────── staff: invite / status / revoke ─────────────────────────────

public sealed record PortalAccessDto(bool HasAccount, string? AccountEmail, bool AccountDisabled, DateTime? InvitationExpiresAt);

public sealed record GetPortalAccessQuery(int PatientId) : IRequest<PortalAccessDto>;

public sealed class GetPortalAccessQueryHandler : IRequestHandler<GetPortalAccessQuery, PortalAccessDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IPortalAccountService _accounts;
    private readonly IDateTime _clock;

    public GetPortalAccessQueryHandler(IHrmsDbContext db, IPortalAccountService accounts, IDateTime clock)
    {
        _db = db;
        _accounts = accounts;
        _clock = clock;
    }

    public async Task<PortalAccessDto> Handle(GetPortalAccessQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException("Patient not found.");
        var account = await _accounts.FindByPatientAsync(r.PatientId, ct);
        var now = _clock.UtcNow;
        var invite = await _db.PatientPortalInvitations.AsNoTracking()
            .Where(i => i.PatientId == r.PatientId && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now && i.FailedAttempts < PortalCode.MaxFailedAttempts)
            .OrderByDescending(i => i.ExpiresAt).Select(i => (DateTime?)i.ExpiresAt).FirstOrDefaultAsync(ct);
        return new PortalAccessDto(account is not null, account?.Email, account?.IsDisabled ?? false, invite);
    }
}

public sealed record PortalInvitationDto(string Code, DateTime ExpiresAt, string PatientName, string MedicalRecordNumber);

/// <summary>New one-time code for the patient; any earlier open code stops working.</summary>
public sealed record CreatePortalInvitationCommand(int PatientId) : IRequest<PortalInvitationDto>;

public sealed class CreatePortalInvitationCommandHandler : IRequestHandler<CreatePortalInvitationCommand, PortalInvitationDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IPortalAccountService _accounts;
    private readonly ICurrentUserService _user;
    private readonly IDateTime _clock;

    public CreatePortalInvitationCommandHandler(IHrmsDbContext db, IPortalAccountService accounts, ICurrentUserService user, IDateTime clock)
    {
        _db = db;
        _accounts = accounts;
        _user = user;
        _clock = clock;
    }

    public async Task<PortalInvitationDto> Handle(CreatePortalInvitationCommand r, CancellationToken ct)
    {
        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == r.PatientId, ct)
                      ?? throw new NotFoundException("Patient not found.");
        if (patient.DateOfBirth is null)
            throw new InvalidOperationException("Record the patient's date of birth first: it is checked when the account is activated.");
        if (await _accounts.FindByPatientAsync(patient.Id, ct) is { IsDisabled: false })
            throw new InvalidOperationException("This patient already has an active portal account.");

        var now = _clock.UtcNow;
        foreach (var open in await _db.PatientPortalInvitations.Where(i => i.PatientId == patient.Id && i.UsedAt == null && i.RevokedAt == null).ToListAsync(ct))
            open.RevokedAt = now;

        var code = PortalCode.New();
        var invitation = new PatientPortalInvitation
        {
            PatientId = patient.Id,
            CodeHash = PortalCode.Hash(code),
            ExpiresAt = now.Add(PortalCode.Lifetime),
            CreatedByName = _user.UserName
        };
        _db.PatientPortalInvitations.Add(invitation);
        await _db.SaveChangesAsync(ct);
        return new PortalInvitationDto(code, invitation.ExpiresAt, patient.FullName, patient.MedicalRecordNumber);
    }
}

public sealed record RevokePortalAccessCommand(int PatientId) : IRequest<Unit>;

public sealed class RevokePortalAccessCommandHandler : IRequestHandler<RevokePortalAccessCommand, Unit>
{
    private readonly IHrmsDbContext _db;
    private readonly IPortalAccountService _accounts;
    private readonly IDateTime _clock;

    public RevokePortalAccessCommandHandler(IHrmsDbContext db, IPortalAccountService accounts, IDateTime clock)
    {
        _db = db;
        _accounts = accounts;
        _clock = clock;
    }

    public async Task<Unit> Handle(RevokePortalAccessCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new NotFoundException("Patient not found.");
        foreach (var open in await _db.PatientPortalInvitations.Where(i => i.PatientId == r.PatientId && i.UsedAt == null && i.RevokedAt == null).ToListAsync(ct))
            open.RevokedAt = _clock.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _accounts.DisableAsync(r.PatientId, ct);
        return Unit.Value;
    }
}

// ───────────────────────────── anonymous: activation ─────────────────────────────

/// <summary>Outcome of an activation: a wrong code/record/birth date is a normal result (so the failed-attempt counter is committed), not an exception.</summary>
public sealed record PortalActivationResult(bool Succeeded, string? Error);

public sealed record ActivatePortalAccountCommand(string MedicalRecordNumber, DateOnly DateOfBirth, string Code, string Email, string Password)
    : IRequest<PortalActivationResult>;

public sealed class ActivatePortalAccountCommandValidator : AbstractValidator<ActivatePortalAccountCommand>
{
    public ActivatePortalAccountCommandValidator()
    {
        RuleFor(x => x.MedicalRecordNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
    }
}

/// <summary>
/// Creates the patient's account from a one-time code. The code is looked up first; the record number and date of
/// birth must then match that code's patient. Every mismatch gets the same message (no hint which part was wrong),
/// and a code is burnt after <see cref="PortalCode.MaxFailedAttempts"/> failed tries.
/// </summary>
public sealed class ActivatePortalAccountCommandHandler : IRequestHandler<ActivatePortalAccountCommand, PortalActivationResult>
{
    public const string Mismatch = "These details do not match an active invitation. Check them or ask the reception desk for a new code.";

    private readonly IHrmsDbContext _db;
    private readonly IPortalAccountService _accounts;
    private readonly IDateTime _clock;

    public ActivatePortalAccountCommandHandler(IHrmsDbContext db, IPortalAccountService accounts, IDateTime clock)
    {
        _db = db;
        _accounts = accounts;
        _clock = clock;
    }

    public async Task<PortalActivationResult> Handle(ActivatePortalAccountCommand r, CancellationToken ct)
    {
        var now = _clock.UtcNow;
        var hash = PortalCode.Hash(r.Code);
        var invitation = await _db.PatientPortalInvitations
            .FirstOrDefaultAsync(i => i.CodeHash == hash && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now, ct);
        if (invitation is null || invitation.FailedAttempts >= PortalCode.MaxFailedAttempts)
            return new PortalActivationResult(false, Mismatch);

        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == invitation.PatientId, ct);
        var matches = patient is not null &&
                      string.Equals(patient.MedicalRecordNumber.Trim(), r.MedicalRecordNumber.Trim(), StringComparison.OrdinalIgnoreCase) &&
                      patient.DateOfBirth is DateTime dob && DateOnly.FromDateTime(dob) == r.DateOfBirth;
        if (!matches)
        {
            invitation.FailedAttempts++;
            await _db.SaveChangesAsync(ct);
            return new PortalActivationResult(false, Mismatch);
        }
        if (await _accounts.FindByPatientAsync(patient!.Id, ct) is not null)
            throw new InvalidOperationException("A portal account already exists for this patient. Use \"Sign in\" or ask the reception desk.");
        if (await _accounts.EmailExistsAsync(r.Email, ct))
            throw new InvalidOperationException("This email address is already used by another account.");

        await _accounts.CreateAsync(r.Email.Trim(), r.Password, patient.Id, patient.HospitalId, ct);
        invitation.UsedAt = now;
        await _db.SaveChangesAsync(ct);
        return new PortalActivationResult(true, null);
    }
}
