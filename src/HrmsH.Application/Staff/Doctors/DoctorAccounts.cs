using FluentValidation;
using HrmsH.Application.Patients.Commands;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Security;
using HrmsH.Application.Staff.Commands;
using HrmsH.Application.Staff.Doctors.Commands;
using HrmsH.Application.Staff.Dtos;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Staff.Doctors;

/// <summary>Sign-in accounts (ASP.NET Identity lives in Infrastructure; this keeps the Application layer free of it).</summary>
public interface IUserAccountService
{
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    /// <summary>Creates the account and adds it to <paramref name="role"/>. Throws InvalidOperationException with Identity's reasons.</summary>
    Task<int> CreateAsync(string email, string password, int? hospitalId, string role, CancellationToken ct = default);
}

// ───────────────────────────── current doctor ("me") ─────────────────────────────

public sealed class DoctorMeDto
{
    public int StaffMemberId { get; init; }
    public required string FullName { get; init; }
    public int? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
}

public sealed record GetCurrentDoctorQuery : IRequest<DoctorMeDto>;

public sealed class GetCurrentDoctorQueryHandler : IRequestHandler<GetCurrentDoctorQuery, DoctorMeDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetCurrentDoctorQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<DoctorMeDto> Handle(GetCurrentDoctorQuery request, CancellationToken ct)
    {
        if (_user.UserId is not int uid) throw new NotFoundException("User not found.");
        return await _db.StaffMembers.AsNoTracking()
                   .Where(s => s.UserId == uid && s.StaffType == StaffType.Doctor)
                   .Select(s => new DoctorMeDto
                   {
                       StaffMemberId = s.Id,
                       FullName = s.FullName,
                       DepartmentId = s.DepartmentId,
                       DepartmentName = _db.Departments.Where(d => d.Id == s.DepartmentId).Select(d => d.Name).FirstOrDefault()
                   })
                   .FirstOrDefaultAsync(ct)
               ?? throw new NotFoundException("Current user is not a doctor.");
    }
}

// ───────────────────────────── create doctor + account ─────────────────────────────

public sealed record CreateDoctorWithAccountCommand(
    string Email,
    string Password,
    string FullName,
    string? Phone,
    int? FacilityId,
    int? DepartmentId,
    string? Specialty,
    string? LicenseNumber) : IRequest<DoctorDto>;

public sealed class CreateDoctorWithAccountCommandValidator : AbstractValidator<CreateDoctorWithAccountCommand>
{
    public CreateDoctorWithAccountCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().WithMessage("Email and password are required.");
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).ValidPhone();
        RuleFor(x => x.Specialty).MaximumLength(200);
        RuleFor(x => x.LicenseNumber).MaximumLength(100);
    }
}

/// <summary>
/// Account, staff record and doctor profile in one transaction: if any step fails, no half-created doctor
/// (e.g. a sign-in account without a staff record) is left behind.
/// </summary>
public sealed class CreateDoctorWithAccountCommandHandler : IRequestHandler<CreateDoctorWithAccountCommand, DoctorDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IUserAccountService _accounts;
    private readonly IMediator _mediator;

    public CreateDoctorWithAccountCommandHandler(IHrmsDbContext db, ICurrentUserService user, IUserAccountService accounts, IMediator mediator)
    {
        _db = db;
        _user = user;
        _accounts = accounts;
        _mediator = mediator;
    }

    public async Task<DoctorDto> Handle(CreateDoctorWithAccountCommand r, CancellationToken ct)
    {
        var email = r.Email.Trim();
        if (await _accounts.EmailExistsAsync(email, ct))
            throw new InvalidOperationException("A user with this email already exists.");

        // Non-super admins may only create doctors in a facility of their own hospital.
        int? hospitalId = null;
        if (r.FacilityId is int fid)
            hospitalId = await _db.Facilities.AsNoTracking()
                .Where(f => f.Id == fid && (_user.IsSuperAdmin || f.HospitalId == _user.HospitalId))
                .Select(f => (int?)f.HospitalId)
                .FirstOrDefaultAsync(ct);
        if (!_user.IsSuperAdmin && hospitalId is null)
            throw new InvalidOperationException("Invalid facility for your hospital scope.");
        if (r.DepartmentId is int depId && r.FacilityId is int facility &&
            !await _db.Departments.AnyAsync(d => d.Id == depId && d.FacilityId == facility, ct))
            throw new InvalidOperationException("The department does not belong to the selected facility.");

        var userId = await _accounts.CreateAsync(email, r.Password, hospitalId, HrmsH.Domain.Identity.SystemRoles.Doctor, ct);

        var staff = await _mediator.Send(new CreateStaffMemberCommand(
            r.FullName.Trim(), StaffType.Doctor, Clean(r.Phone), email, r.DepartmentId, userId,
            r.FacilityId is int f ? new[] { f } : null), ct);

        return await _mediator.Send(new UpsertDoctorProfileCommand(staff.Id, Clean(r.Specialty), Clean(r.LicenseNumber)), ct);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
