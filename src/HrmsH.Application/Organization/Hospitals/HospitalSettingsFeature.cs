using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using static HrmsH.Application.Common.Localization.Tr;

namespace HrmsH.Application.Organization.Hospitals;

// Hospital settings: identity, legal/fiscal numbers, contacts, bank and branding (logo, colour, footer)
// that documents print in their header and footer. A hospital's administrators and managers edit their
// own hospital; a super admin may edit any.

public sealed class HospitalSettingsDto
{
    public int HospitalId { get; init; }
    public string Name { get; init; } = default!;
    public string? Code { get; init; }
    public string? LegalName { get; init; }
    public string? TaxNumber { get; init; }
    public string? BusinessNumber { get; init; }
    public string? Address { get; init; }
    public string? City { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Website { get; init; }
    public string? BankName { get; init; }
    public string? BankAccount { get; init; }
    public string? BrandColor { get; init; }
    public string? DocumentFooter { get; init; }
    public decimal DiscountLimitStaffPercent { get; init; }
    public decimal DiscountLimitFinancePercent { get; init; }
    public bool HasLogo { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public sealed record HospitalLogo(byte[] Content, string ContentType);

internal static class HospitalScope
{
    /// <summary>The hospital the caller may manage: their own, or any one for a super admin.</summary>
    public static int Resolve(ICurrentUserService user, int? requested)
    {
        if (user.IsSuperAdmin)
        {
            return requested ?? user.HospitalId
                ?? throw new ValidationException([new FluentValidation.Results.ValidationFailure("HospitalId", T("Choose a hospital first."))]);
        }

        if (user.HospitalId is not int own)
            throw new ForbiddenAccessException(T("Your account is not linked to a hospital."));
        if (requested is int r && r != own)
            throw new ForbiddenAccessException(T("You can only manage your own hospital's settings."));
        return own;
    }
}

// ---------------------------------------------------------------- read

public sealed record GetHospitalSettingsQuery(int? HospitalId) : IRequest<HospitalSettingsDto>;

public sealed class GetHospitalSettingsQueryHandler : IRequestHandler<GetHospitalSettingsQuery, HospitalSettingsDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetHospitalSettingsQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<HospitalSettingsDto> Handle(GetHospitalSettingsQuery request, CancellationToken ct)
    {
        var id = HospitalScope.Resolve(_user, request.HospitalId);
        return await _db.Hospitals.AsNoTracking()
            .Where(h => h.Id == id)
            .Select(h => new HospitalSettingsDto
            {
                HospitalId = h.Id,
                Name = h.Name,
                Code = h.Code,
                LegalName = h.LegalName,
                TaxNumber = h.TaxNumber,
                BusinessNumber = h.BusinessNumber,
                Address = h.Address,
                City = h.City,
                Phone = h.Phone,
                Email = h.Email,
                Website = h.Website,
                BankName = h.BankName,
                BankAccount = h.BankAccount,
                BrandColor = h.BrandColor,
                DocumentFooter = h.DocumentFooter,
                DiscountLimitStaffPercent = h.DiscountLimitStaffPercent,
                DiscountLimitFinancePercent = h.DiscountLimitFinancePercent,
                HasLogo = h.Logo != null,
                UpdatedAt = h.UpdatedAt,
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(T("Hospital not found."));
    }
}

public sealed record GetHospitalLogoQuery(int? HospitalId) : IRequest<HospitalLogo?>;

public sealed class GetHospitalLogoQueryHandler : IRequestHandler<GetHospitalLogoQuery, HospitalLogo?>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public GetHospitalLogoQueryHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<HospitalLogo?> Handle(GetHospitalLogoQuery request, CancellationToken ct)
    {
        var id = HospitalScope.Resolve(_user, request.HospitalId);
        var row = await _db.Hospitals.AsNoTracking()
            .Where(h => h.Id == id)
            .Select(h => new { h.Logo, h.LogoContentType })
            .FirstOrDefaultAsync(ct);
        return row?.Logo is { Length: > 0 } logo ? new HospitalLogo(logo, row.LogoContentType ?? "image/png") : null;
    }
}

// ---------------------------------------------------------------- update

public sealed record UpdateHospitalSettingsCommand : IRequest<HospitalSettingsDto>
{
    public int? HospitalId { get; init; }
    public string Name { get; init; } = default!;
    public string? LegalName { get; init; }
    public string? TaxNumber { get; init; }
    public string? BusinessNumber { get; init; }
    public string? Address { get; init; }
    public string? City { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Website { get; init; }
    public string? BankName { get; init; }
    public string? BankAccount { get; init; }
    public string? BrandColor { get; init; }
    public string? DocumentFooter { get; init; }
    /// <summary>Null keeps the current value.</summary>
    public decimal? DiscountLimitStaffPercent { get; init; }
    public decimal? DiscountLimitFinancePercent { get; init; }
}

public sealed class UpdateHospitalSettingsCommandValidator : AbstractValidator<UpdateHospitalSettingsCommand>
{
    public UpdateHospitalSettingsCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(_ => T("Name is required.")).MaximumLength(200);
        RuleFor(x => x.LegalName).MaximumLength(200);
        RuleFor(x => x.TaxNumber).MaximumLength(50).Matches(@"^[0-9A-Za-z\- ]*$").WithMessage(_ => T("The fiscal number may contain only letters, digits and dashes."));
        RuleFor(x => x.BusinessNumber).MaximumLength(50).Matches(@"^[0-9A-Za-z\- ]*$").WithMessage(_ => T("The business number may contain only letters, digits and dashes."));
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(50).Matches(@"^[0-9+()\- /]*$").WithMessage(_ => T("Enter a valid phone number."));
        RuleFor(x => x.Email).MaximumLength(200).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).WithMessage(_ => T("Enter a valid email address."));
        RuleFor(x => x.Website).MaximumLength(200);
        RuleFor(x => x.BankName).MaximumLength(100);
        RuleFor(x => x.BankAccount).MaximumLength(50).Matches(@"^[0-9A-Za-z ]*$").WithMessage(_ => T("The account number may contain only letters, digits and spaces."));
        RuleFor(x => x.BrandColor).Matches("^#[0-9A-Fa-f]{6}$").When(x => !string.IsNullOrWhiteSpace(x.BrandColor)).WithMessage(_ => T("Choose a colour in the form #RRGGBB."));
        RuleFor(x => x.DocumentFooter).MaximumLength(500);
        RuleFor(x => x.DiscountLimitStaffPercent).InclusiveBetween(0, 100).When(x => x.DiscountLimitStaffPercent.HasValue);
        RuleFor(x => x.DiscountLimitFinancePercent).InclusiveBetween(0, 100).When(x => x.DiscountLimitFinancePercent.HasValue);
    }
}

public sealed class UpdateHospitalSettingsCommandHandler : IRequestHandler<UpdateHospitalSettingsCommand, HospitalSettingsDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IMediator _mediator;

    public UpdateHospitalSettingsCommandHandler(IHrmsDbContext db, ICurrentUserService user, IMediator mediator)
    {
        _db = db;
        _user = user;
        _mediator = mediator;
    }

    public async Task<HospitalSettingsDto> Handle(UpdateHospitalSettingsCommand request, CancellationToken ct)
    {
        var id = HospitalScope.Resolve(_user, request.HospitalId);
        var h = await _db.Hospitals.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException(T("Hospital not found."));

        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        h.Name = request.Name.Trim();
        h.LegalName = Clean(request.LegalName);
        h.TaxNumber = Clean(request.TaxNumber);
        h.BusinessNumber = Clean(request.BusinessNumber);
        h.Address = Clean(request.Address);
        h.City = Clean(request.City);
        h.Phone = Clean(request.Phone);
        h.Email = Clean(request.Email);
        h.Website = Clean(request.Website);
        h.BankName = Clean(request.BankName);
        h.BankAccount = Clean(request.BankAccount)?.ToUpperInvariant();
        h.BrandColor = Clean(request.BrandColor)?.ToUpperInvariant();
        h.DocumentFooter = Clean(request.DocumentFooter);
        if (request.DiscountLimitStaffPercent is decimal staff) h.DiscountLimitStaffPercent = staff;
        if (request.DiscountLimitFinancePercent is decimal finance) h.DiscountLimitFinancePercent = finance;
        await _db.SaveChangesAsync(ct);

        return await _mediator.Send(new GetHospitalSettingsQuery(id), ct);
    }
}

// ---------------------------------------------------------------- logo

public sealed record UploadHospitalLogoCommand(int? HospitalId, byte[] Content, string ContentType) : IRequest<HospitalSettingsDto>;

public sealed class UploadHospitalLogoCommandValidator : AbstractValidator<UploadHospitalLogoCommand>
{
    public const int MaxBytes = 512 * 1024;

    /// <summary>Raster formats only: an SVG could carry script when opened directly.</summary>
    public static readonly IReadOnlyList<string> AllowedTypes = ["image/png", "image/jpeg", "image/webp"];

    public UploadHospitalLogoCommandValidator()
    {
        RuleFor(x => x.Content).NotEmpty().WithMessage(_ => T("Choose an image file."))
            .Must(c => c.Length <= MaxBytes).WithMessage(_ => T("The logo must be 512 KB or smaller."))
            .Must(LooksLikeImage).WithMessage(_ => T("The file is not a PNG, JPEG or WebP image."));
        RuleFor(x => x.ContentType).Must(t => AllowedTypes.Contains(t)).WithMessage(_ => T("The logo must be a PNG, JPEG or WebP image."));
    }

    /// <summary>Checks the file signature, so a renamed file of another type is refused.</summary>
    private static bool LooksLikeImage(byte[] c) =>
        c.Length > 12 && (
            (c[0] == 0x89 && c[1] == 0x50 && c[2] == 0x4E && c[3] == 0x47) ||                 // PNG
            (c[0] == 0xFF && c[1] == 0xD8 && c[2] == 0xFF) ||                                 // JPEG
            (c[0] == 0x52 && c[1] == 0x49 && c[2] == 0x46 && c[3] == 0x46 &&
             c[8] == 0x57 && c[9] == 0x45 && c[10] == 0x42 && c[11] == 0x50));               // WebP
}

public sealed class UploadHospitalLogoCommandHandler : IRequestHandler<UploadHospitalLogoCommand, HospitalSettingsDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IMediator _mediator;

    public UploadHospitalLogoCommandHandler(IHrmsDbContext db, ICurrentUserService user, IMediator mediator)
    {
        _db = db;
        _user = user;
        _mediator = mediator;
    }

    public async Task<HospitalSettingsDto> Handle(UploadHospitalLogoCommand request, CancellationToken ct)
    {
        var id = HospitalScope.Resolve(_user, request.HospitalId);
        var h = await _db.Hospitals.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException(T("Hospital not found."));
        h.Logo = request.Content;
        h.LogoContentType = request.ContentType;
        await _db.SaveChangesAsync(ct);
        return await _mediator.Send(new GetHospitalSettingsQuery(id), ct);
    }
}

public sealed record DeleteHospitalLogoCommand(int? HospitalId) : IRequest<HospitalSettingsDto>;

public sealed class DeleteHospitalLogoCommandHandler : IRequestHandler<DeleteHospitalLogoCommand, HospitalSettingsDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IMediator _mediator;

    public DeleteHospitalLogoCommandHandler(IHrmsDbContext db, ICurrentUserService user, IMediator mediator)
    {
        _db = db;
        _user = user;
        _mediator = mediator;
    }

    public async Task<HospitalSettingsDto> Handle(DeleteHospitalLogoCommand request, CancellationToken ct)
    {
        var id = HospitalScope.Resolve(_user, request.HospitalId);
        var h = await _db.Hospitals.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException(T("Hospital not found."));
        h.Logo = null;
        h.LogoContentType = null;
        await _db.SaveChangesAsync(ct);
        return await _mediator.Send(new GetHospitalSettingsQuery(id), ct);
    }
}
