using System.Globalization;
using System.Text;
using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Models;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Insurance;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Insurance;

// ============================== DTOs ==============================

public sealed record InsurancePlanDto(int Id, int InsurerId, string Name, decimal ServicesCoveragePercent, decimal LaboratoryCoveragePercent,
    decimal PharmacyCoveragePercent, decimal CopayPerInvoice, decimal? AnnualLimit, bool IsActive);

public sealed record InsurerDto(int Id, string Name, string? Code, string? Phone, string? Email, int PaymentTermsDays, bool IsActive,
    IReadOnlyList<InsurancePlanDto> Plans);

public sealed record PatientInsuranceDto(int Id, int PatientId, int InsurancePlanId, string PlanName, int InsurerId, string InsurerName,
    string PolicyNumber, string? HolderName, DateTime ValidFrom, DateTime? ValidTo, bool IsPrimary, bool IsActive, bool IsValidToday);

public sealed class InvoiceInsuranceDto
{
    public int InvoiceId { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal InsurerAmount { get; init; }
    public decimal PatientAmount { get; init; }
    public decimal PatientPaid { get; init; }
    public decimal InsurerPaid { get; init; }
    public int? PatientInsuranceId { get; init; }
    public string? PolicyLabel { get; init; }
    public ClaimDto? Claim { get; init; }
}

public sealed class ClaimDto
{
    public int Id { get; init; }
    public required string ClaimNumber { get; init; }
    public int InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    public int PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public int InsurerId { get; init; }
    public string InsurerName { get; init; } = string.Empty;
    public string PolicyNumber { get; init; } = string.Empty;
    public decimal ClaimedAmount { get; init; }
    public decimal? ApprovedAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public ClaimStatus Status { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public DateTime? DecidedAt { get; init; }
    public DateTime? PaidAt { get; init; }
    public string? DecisionNote { get; init; }
    /// <summary>Days since submission while the insurer still owes money.</summary>
    public int? DaysOutstanding { get; init; }
    public bool IsOverdue { get; init; }
}

// ============================== Shared ==============================

public static class InsuranceMath
{
    public enum LineKind { Service, Laboratory, Pharmacy }

    public static LineKind KindOf(InvoiceItem item) =>
        item.LaboratoryOrderItemId is not null ? LineKind.Laboratory
        : item.ProductId is not null || item.PrescriptionItemId is not null ? LineKind.Pharmacy
        : LineKind.Service;

    /// <summary>
    /// Insurer share of an invoice: coverage % per line kind, minus the plan's co-payment,
    /// capped by what is left of the annual limit. Rounded to cents, never negative.
    /// </summary>
    public static decimal InsurerShare(IEnumerable<InvoiceItem> items, InsurancePlan plan, decimal usedThisYear)
    {
        var covered = items.Sum(i => i.LineTotal * KindOf(i) switch
        {
            LineKind.Laboratory => plan.LaboratoryCoveragePercent,
            LineKind.Pharmacy => plan.PharmacyCoveragePercent,
            _ => plan.ServicesCoveragePercent
        } / 100m);
        var share = Math.Max(0, covered - plan.CopayPerInvoice);
        if (plan.AnnualLimit is decimal limit)
            share = Math.Min(share, Math.Max(0, limit - usedThisYear));
        return Math.Round(share, 2, MidpointRounding.AwayFromZero);
    }

    public static void RefreshStatus(Invoice invoice)
    {
        if (invoice.Status == InvoiceStatus.Cancelled)
            return;
        invoice.Status = invoice.PaidAmount >= invoice.TotalAmount ? InvoiceStatus.Paid
            : invoice.PaidAmount > 0 ? InvoiceStatus.PartiallyPaid
            : InvoiceStatus.Unpaid;
    }

    /// <summary>Books an insurer payment against a claim: payment row, claim and invoice totals, statuses.</summary>
    public static void ApplyClaimPayment(IHrmsDbContext db, InsuranceClaim claim, decimal amount, string? reference, DateTime paymentDate, DateTime nowUtc)
    {
        db.Payments.Add(new Payment
        {
            FacilityId = claim.Invoice.FacilityId,
            InvoiceId = claim.InvoiceId,
            InsuranceClaimId = claim.Id,
            PaymentDate = paymentDate,
            Amount = amount,
            Method = "Insurance",
            Reference = string.IsNullOrWhiteSpace(reference) ? claim.ClaimNumber : reference.Trim()
        });
        claim.PaidAmount += amount;
        claim.Invoice.PaidAmount += amount;
        RefreshStatus(claim.Invoice);
        if (claim.PaidAmount >= claim.ApprovedAmount)
        {
            claim.Status = ClaimStatus.Paid;
            claim.PaidAt = nowUtc;
        }
    }

    /// <summary>Amount already paid by the patient (payments not coming from a claim).</summary>
    public static async Task<decimal> PatientPaidAsync(IHrmsDbContext db, int invoiceId, CancellationToken ct) =>
        await db.Payments.Where(p => p.InvoiceId == invoiceId && p.InsuranceClaimId == null).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

    public static IQueryable<ClaimDto> Project(IHrmsDbContext db, IQueryable<InsuranceClaim> q, DateTime nowUtc) =>
        q.Select(c => new
        {
            Claim = c,
            InvoiceNumber = c.Invoice.InvoiceNumber,
            PatientName = db.Patients.Where(p => p.Id == c.PatientId).Select(p => p.FullName).FirstOrDefault(),
            Insurer = db.Insurers.Where(i => i.Id == c.InsurerId).Select(i => new { i.Name, i.PaymentTermsDays }).FirstOrDefault(),
            Policy = db.PatientInsurances.Where(p => p.Id == c.PatientInsuranceId).Select(p => p.PolicyNumber).FirstOrDefault()
        })
        .Select(x => new ClaimDto
        {
            Id = x.Claim.Id,
            ClaimNumber = x.Claim.ClaimNumber,
            InvoiceId = x.Claim.InvoiceId,
            InvoiceNumber = x.InvoiceNumber,
            PatientId = x.Claim.PatientId,
            PatientName = x.PatientName ?? "",
            InsurerId = x.Claim.InsurerId,
            InsurerName = x.Insurer != null ? x.Insurer.Name : "",
            PolicyNumber = x.Policy ?? "",
            ClaimedAmount = x.Claim.ClaimedAmount,
            ApprovedAmount = x.Claim.ApprovedAmount,
            PaidAmount = x.Claim.PaidAmount,
            Status = x.Claim.Status,
            CreatedAt = x.Claim.CreatedAt,
            SubmittedAt = x.Claim.SubmittedAt,
            DecidedAt = x.Claim.DecidedAt,
            PaidAt = x.Claim.PaidAt,
            DecisionNote = x.Claim.DecisionNote,
            DaysOutstanding = x.Claim.SubmittedAt != null &&
                              (x.Claim.Status == ClaimStatus.Submitted || x.Claim.Status == ClaimStatus.Approved || x.Claim.Status == ClaimStatus.PartiallyApproved)
                ? (int?)(nowUtc - x.Claim.SubmittedAt.Value).TotalDays
                : null,
            IsOverdue = x.Claim.SubmittedAt != null && x.Insurer != null &&
                        (x.Claim.Status == ClaimStatus.Submitted || x.Claim.Status == ClaimStatus.Approved || x.Claim.Status == ClaimStatus.PartiallyApproved) &&
                        x.Claim.SubmittedAt.Value.AddDays(x.Insurer.PaymentTermsDays) < nowUtc
        });
}

// ============================== Insurers & plans ==============================

public sealed record GetInsurersQuery(bool IncludeInactive = false) : IRequest<IReadOnlyList<InsurerDto>>;

public sealed class GetInsurersQueryHandler : IRequestHandler<GetInsurersQuery, IReadOnlyList<InsurerDto>>
{
    private readonly IHrmsDbContext _db;
    public GetInsurersQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<InsurerDto>> Handle(GetInsurersQuery r, CancellationToken ct)
    {
        var insurers = await _db.Insurers.AsNoTracking()
            .Where(i => r.IncludeInactive || i.IsActive)
            .Include(i => i.Plans)
            .OrderBy(i => i.Name)
            .ToListAsync(ct);
        return insurers.Select(i => new InsurerDto(i.Id, i.Name, i.Code, i.Phone, i.Email, i.PaymentTermsDays, i.IsActive,
            i.Plans.Where(p => !p.IsDeleted && (r.IncludeInactive || p.IsActive)).OrderBy(p => p.Name).Select(ToDto).ToList())).ToList();
    }

    internal static InsurancePlanDto ToDto(InsurancePlan p) => new(p.Id, p.InsurerId, p.Name, p.ServicesCoveragePercent,
        p.LaboratoryCoveragePercent, p.PharmacyCoveragePercent, p.CopayPerInvoice, p.AnnualLimit, p.IsActive);
}

public sealed record SaveInsurerCommand(int? Id, string Name, string? Code, string? Phone, string? Email, int PaymentTermsDays, bool IsActive)
    : IRequest<int>;

public sealed class SaveInsurerCommandValidator : AbstractValidator<SaveInsurerCommand>
{
    public SaveInsurerCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code).MaximumLength(30);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).MaximumLength(200).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.PaymentTermsDays).InclusiveBetween(0, 365);
    }
}

public sealed class SaveInsurerCommandHandler : IRequestHandler<SaveInsurerCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;

    public SaveInsurerCommandHandler(IHrmsDbContext db, ICurrentUserService user)
    {
        _db = db;
        _user = user;
    }

    public async Task<int> Handle(SaveInsurerCommand r, CancellationToken ct)
    {
        var insurer = r.Id is int id
            ? await _db.Insurers.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Insurer not found.")
            : new Insurer { HospitalId = _user.IsSuperAdmin ? null : _user.HospitalId };
        insurer.Name = r.Name.Trim();
        insurer.Code = r.Code?.Trim();
        insurer.Phone = r.Phone?.Trim();
        insurer.Email = r.Email?.Trim();
        insurer.PaymentTermsDays = r.PaymentTermsDays;
        insurer.IsActive = r.IsActive;
        if (r.Id is null)
            _db.Insurers.Add(insurer);
        await _db.SaveChangesAsync(ct);
        return insurer.Id;
    }
}

public sealed record SavePlanCommand(int? Id, int InsurerId, string Name, decimal ServicesCoveragePercent, decimal LaboratoryCoveragePercent,
    decimal PharmacyCoveragePercent, decimal CopayPerInvoice, decimal? AnnualLimit, bool IsActive) : IRequest<InsurancePlanDto>;

public sealed class SavePlanCommandValidator : AbstractValidator<SavePlanCommand>
{
    public SavePlanCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ServicesCoveragePercent).InclusiveBetween(0, 100);
        RuleFor(x => x.LaboratoryCoveragePercent).InclusiveBetween(0, 100);
        RuleFor(x => x.PharmacyCoveragePercent).InclusiveBetween(0, 100);
        RuleFor(x => x.CopayPerInvoice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AnnualLimit).GreaterThan(0).When(x => x.AnnualLimit.HasValue);
    }
}

public sealed class SavePlanCommandHandler : IRequestHandler<SavePlanCommand, InsurancePlanDto>
{
    private readonly IHrmsDbContext _db;
    public SavePlanCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task<InsurancePlanDto> Handle(SavePlanCommand r, CancellationToken ct)
    {
        if (!await _db.Insurers.AnyAsync(i => i.Id == r.InsurerId, ct))
            throw new NotFoundException("Insurer not found.");
        var plan = r.Id is int id
            ? await _db.InsurancePlans.FirstOrDefaultAsync(p => p.Id == id && p.InsurerId == r.InsurerId, ct) ?? throw new NotFoundException("Plan not found.")
            : new InsurancePlan { InsurerId = r.InsurerId };
        plan.Name = r.Name.Trim();
        plan.ServicesCoveragePercent = r.ServicesCoveragePercent;
        plan.LaboratoryCoveragePercent = r.LaboratoryCoveragePercent;
        plan.PharmacyCoveragePercent = r.PharmacyCoveragePercent;
        plan.CopayPerInvoice = r.CopayPerInvoice;
        plan.AnnualLimit = r.AnnualLimit;
        plan.IsActive = r.IsActive;
        if (r.Id is null)
            _db.InsurancePlans.Add(plan);
        await _db.SaveChangesAsync(ct);
        return GetInsurersQueryHandler.ToDto(plan);
    }
}

// ============================== Patient policies ==============================

public sealed record GetPatientInsurancesQuery(int PatientId) : IRequest<IReadOnlyList<PatientInsuranceDto>>;

public sealed class GetPatientInsurancesQueryHandler : IRequestHandler<GetPatientInsurancesQuery, IReadOnlyList<PatientInsuranceDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetPatientInsurancesQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<IReadOnlyList<PatientInsuranceDto>> Handle(GetPatientInsurancesQuery r, CancellationToken ct)
    {
        var today = _clock.UtcNow.Date;
        return await _db.PatientInsurances.AsNoTracking()
            .Where(p => p.PatientId == r.PatientId)
            .OrderByDescending(p => p.IsActive).ThenByDescending(p => p.IsPrimary).ThenByDescending(p => p.ValidFrom)
            .Select(p => new PatientInsuranceDto(p.Id, p.PatientId, p.InsurancePlanId, p.InsurancePlan.Name, p.InsurancePlan.InsurerId,
                p.InsurancePlan.Insurer.Name, p.PolicyNumber, p.HolderName, p.ValidFrom, p.ValidTo, p.IsPrimary, p.IsActive,
                p.IsActive && p.ValidFrom <= today && (p.ValidTo == null || p.ValidTo >= today)))
            .ToListAsync(ct);
    }
}

public sealed record SavePatientInsuranceCommand(int? Id, int PatientId, int InsurancePlanId, string PolicyNumber, string? HolderName,
    DateTime ValidFrom, DateTime? ValidTo, bool IsPrimary, bool IsActive) : IRequest<int>;

public sealed class SavePatientInsuranceCommandValidator : AbstractValidator<SavePatientInsuranceCommand>
{
    public SavePatientInsuranceCommandValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.InsurancePlanId).GreaterThan(0);
        RuleFor(x => x.PolicyNumber).NotEmpty().MaximumLength(60);
        RuleFor(x => x.HolderName).MaximumLength(200);
        RuleFor(x => x).Must(x => x.ValidTo is null || x.ValidTo >= x.ValidFrom).WithMessage("'Valid to' must be after 'valid from'.");
    }
}

public sealed class SavePatientInsuranceCommandHandler : IRequestHandler<SavePatientInsuranceCommand, int>
{
    private readonly IHrmsDbContext _db;
    public SavePatientInsuranceCommandHandler(IHrmsDbContext db) => _db = db;

    public async Task<int> Handle(SavePatientInsuranceCommand r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct))
            throw new NotFoundException("Patient not found.");
        if (!await _db.InsurancePlans.AnyAsync(p => p.Id == r.InsurancePlanId && p.IsActive, ct))
            throw new NotFoundException("Insurance plan not found or inactive.");

        var policy = r.Id is int id
            ? await _db.PatientInsurances.FirstOrDefaultAsync(p => p.Id == id && p.PatientId == r.PatientId, ct) ?? throw new NotFoundException("Policy not found.")
            : new PatientInsurance { PatientId = r.PatientId };
        policy.InsurancePlanId = r.InsurancePlanId;
        policy.PolicyNumber = r.PolicyNumber.Trim();
        policy.HolderName = r.HolderName?.Trim();
        policy.ValidFrom = r.ValidFrom.Date;
        policy.ValidTo = r.ValidTo?.Date;
        policy.IsPrimary = r.IsPrimary;
        policy.IsActive = r.IsActive;
        if (r.Id is null)
            _db.PatientInsurances.Add(policy);

        // Only one primary policy per patient.
        if (r.IsPrimary)
        {
            var others = await _db.PatientInsurances.Where(p => p.PatientId == r.PatientId && p.Id != policy.Id && p.IsPrimary).ToListAsync(ct);
            others.ForEach(o => o.IsPrimary = false);
        }

        await _db.SaveChangesAsync(ct);
        return policy.Id;
    }
}

// ============================== Invoice coverage ==============================

public sealed record GetInvoiceInsuranceQuery(int InvoiceId) : IRequest<InvoiceInsuranceDto>;

public sealed class GetInvoiceInsuranceQueryHandler : IRequestHandler<GetInvoiceInsuranceQuery, InvoiceInsuranceDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public GetInvoiceInsuranceQueryHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<InvoiceInsuranceDto> Handle(GetInvoiceInsuranceQuery r, CancellationToken ct)
    {
        var invoice = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == r.InvoiceId, ct)
            ?? throw new NotFoundException("Invoice not found.");
        var payments = await _db.Payments.AsNoTracking().Where(p => p.InvoiceId == invoice.Id)
            .Select(p => new { p.Amount, p.InsuranceClaimId }).ToListAsync(ct);
        var claim = await InsuranceMath.Project(_db, _db.InsuranceClaims.AsNoTracking()
                .Where(c => c.InvoiceId == invoice.Id && c.Status != ClaimStatus.Cancelled), _clock.UtcNow)
            .FirstOrDefaultAsync(ct);
        var policy = invoice.PatientInsuranceId is int pid
            ? await _db.PatientInsurances.AsNoTracking().Where(p => p.Id == pid)
                .Select(p => p.InsurancePlan.Insurer.Name + " · " + p.InsurancePlan.Name + " · " + p.PolicyNumber).FirstOrDefaultAsync(ct)
            : null;

        return new InvoiceInsuranceDto
        {
            InvoiceId = invoice.Id,
            TotalAmount = invoice.TotalAmount,
            InsurerAmount = invoice.InsurerAmount,
            PatientAmount = invoice.PatientAmount,
            PatientPaid = payments.Where(p => p.InsuranceClaimId == null).Sum(p => p.Amount),
            InsurerPaid = payments.Where(p => p.InsuranceClaimId != null).Sum(p => p.Amount),
            PatientInsuranceId = invoice.PatientInsuranceId,
            PolicyLabel = policy,
            Claim = claim
        };
    }
}

/// <summary>
/// Applies a policy to an invoice (splits it into patient and insurer shares and prepares a draft claim),
/// or removes it when <see cref="PatientInsuranceId"/> is null. Only possible while the claim is a draft.
/// </summary>
public sealed record ApplyInsuranceCommand(int InvoiceId, int? PatientInsuranceId) : IRequest<InvoiceInsuranceDto>;

public sealed class ApplyInsuranceCommandHandler : IRequestHandler<ApplyInsuranceCommand, InvoiceInsuranceDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IMediator _mediator;

    public ApplyInsuranceCommandHandler(IHrmsDbContext db, IMediator mediator)
    {
        _db = db;
        _mediator = mediator;
    }

    public async Task<InvoiceInsuranceDto> Handle(ApplyInsuranceCommand r, CancellationToken ct)
    {
        var invoice = await _db.Invoices.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == r.InvoiceId, ct)
            ?? throw new NotFoundException("Invoice not found.");
        if (invoice.Status == InvoiceStatus.Cancelled)
            throw new InvalidOperationException("The invoice is cancelled.");

        var claim = await _db.InsuranceClaims.FirstOrDefaultAsync(c => c.InvoiceId == invoice.Id && c.Status != ClaimStatus.Cancelled, ct);
        if (claim is not null && claim.Status != ClaimStatus.Draft)
            throw new InvalidOperationException($"Claim {claim.ClaimNumber} has already been submitted; coverage can no longer be changed.");

        if (await _db.InstallmentPlans.AnyAsync(p => p.InvoiceId == invoice.Id && p.Status == InstallmentPlanStatus.Active, ct))
            throw new InvalidOperationException("The invoice has an active installment plan; cancel the plan before changing the insurance.");

        var patientPaid = await InsuranceMath.PatientPaidAsync(_db, invoice.Id, ct);

        if (r.PatientInsuranceId is null)
        {
            invoice.PatientInsuranceId = null;
            invoice.InsurerAmount = 0;
            if (claim is not null)
                claim.Status = ClaimStatus.Cancelled;
        }
        else
        {
            var policy = await _db.PatientInsurances.Include(p => p.InsurancePlan).ThenInclude(p => p.Insurer)
                .FirstOrDefaultAsync(p => p.Id == r.PatientInsuranceId, ct)
                ?? throw new NotFoundException("Policy not found.");
            if (policy.PatientId != invoice.PatientId)
                throw new InvalidOperationException("The policy belongs to another patient.");
            var day = invoice.InvoiceDate.Date;
            if (!policy.IsActive || policy.ValidFrom > day || (policy.ValidTo is DateTime to && to < day))
                throw new InvalidOperationException("The policy was not valid on the invoice date.");
            if (!policy.InsurancePlan.IsActive || !policy.InsurancePlan.Insurer.IsActive)
                throw new InvalidOperationException("The insurance plan is no longer active.");

            var yearStart = new DateTime(day.Year, 1, 1);
            var usedThisYear = await _db.InsuranceClaims
                .Where(c => c.PatientInsuranceId == policy.Id && c.InvoiceId != invoice.Id &&
                            c.Status != ClaimStatus.Cancelled && c.Status != ClaimStatus.Rejected &&
                            c.Invoice.InvoiceDate >= yearStart && c.Invoice.InvoiceDate < yearStart.AddYears(1))
                .SumAsync(c => (decimal?)(c.ApprovedAmount ?? c.ClaimedAmount), ct) ?? 0m;

            // Discounts and credit notes may have brought the invoice below its lines: the insurer never pays more than the invoice.
            var share = Math.Min(InsuranceMath.InsurerShare(invoice.Items, policy.InsurancePlan, usedThisYear), invoice.TotalAmount);
            if (invoice.TotalAmount - share < patientPaid)
                throw new InvalidOperationException("The patient has already paid more than their share; refund the difference before applying insurance.");

            invoice.PatientInsuranceId = policy.Id;
            invoice.InsurerAmount = share;

            if (share > 0)
            {
                if (claim is null)
                {
                    claim = new InsuranceClaim
                    {
                        ClaimNumber = "CLM-TMP-" + Guid.NewGuid().ToString("N")[..8],
                        InvoiceId = invoice.Id,
                        PatientId = invoice.PatientId,
                        Status = ClaimStatus.Draft
                    };
                    _db.InsuranceClaims.Add(claim);
                }
                claim.PatientInsuranceId = policy.Id;
                claim.InsurerId = policy.InsurancePlan.InsurerId;
                claim.ClaimedAmount = share;
            }
            else if (claim is not null)
            {
                claim.Status = ClaimStatus.Cancelled;
            }
        }

        await _db.SaveChangesAsync(ct);
        if (claim is not null && claim.ClaimNumber.StartsWith("CLM-TMP-", StringComparison.Ordinal))
        {
            claim.ClaimNumber = $"CLM-{invoice.InvoiceDate:yyyy}-{claim.Id:D6}";
            await _db.SaveChangesAsync(ct);
        }

        return await _mediator.Send(new GetInvoiceInsuranceQuery(invoice.Id), ct);
    }
}

// ============================== Claims workflow ==============================

public sealed record GetClaimsQuery(ClaimStatus? Status, int? InsurerId, bool OverdueOnly = false, int Page = 1, int PageSize = 25)
    : IRequest<PagedResult<ClaimDto>>;

public sealed class GetClaimsQueryHandler : IRequestHandler<GetClaimsQuery, PagedResult<ClaimDto>>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    private readonly IFacilityContextService _facility;

    public GetClaimsQueryHandler(IHrmsDbContext db, IDateTime clock, IFacilityContextService facility)
    {
        _db = db;
        _clock = clock;
        _facility = facility;
    }

    public async Task<PagedResult<ClaimDto>> Handle(GetClaimsQuery r, CancellationToken ct)
    {
        var q = _db.InsuranceClaims.AsNoTracking().Where(c => c.Status != ClaimStatus.Cancelled);
        if (_facility.ActiveFacilityId is int f)
            q = q.Where(c => c.Invoice.FacilityId == f);
        if (r.Status.HasValue)
            q = q.Where(c => c.Status == r.Status.Value);
        if (r.InsurerId.HasValue)
            q = q.Where(c => c.InsurerId == r.InsurerId.Value);

        var projected = InsuranceMath.Project(_db, q.OrderByDescending(c => c.Id), _clock.UtcNow);
        if (r.OverdueOnly)
            projected = projected.Where(c => c.IsOverdue);

        var page = Math.Max(1, r.Page);
        var size = Math.Clamp(r.PageSize, 1, 200);
        var total = await projected.CountAsync(ct);
        var items = await projected.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<ClaimDto> { Items = items, TotalCount = total };
    }
}

public sealed record SubmitClaimsCommand(IReadOnlyList<int> ClaimIds) : IRequest<int>;

public sealed class SubmitClaimsCommandHandler : IRequestHandler<SubmitClaimsCommand, int>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public SubmitClaimsCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<int> Handle(SubmitClaimsCommand r, CancellationToken ct)
    {
        var ids = r.ClaimIds.Distinct().ToList();
        var claims = await _db.InsuranceClaims.Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        if (claims.Count != ids.Count)
            throw new NotFoundException("One or more claims were not found.");
        var notDraft = claims.FirstOrDefault(c => c.Status != ClaimStatus.Draft);
        if (notDraft is not null)
            throw new InvalidOperationException($"Claim {notDraft.ClaimNumber} is already {notDraft.Status}.");

        foreach (var c in claims)
        {
            c.Status = ClaimStatus.Submitted;
            c.SubmittedAt = _clock.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
        return claims.Count;
    }
}

/// <summary>Records the insurer's decision. Any amount not approved moves to the patient's share of the invoice.</summary>
public sealed record DecideClaimCommand(int ClaimId, decimal ApprovedAmount, string? Note) : IRequest<ClaimDto>;

public sealed class DecideClaimCommandValidator : AbstractValidator<DecideClaimCommand>
{
    public DecideClaimCommandValidator()
    {
        RuleFor(x => x.ApprovedAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Note).NotEmpty().When(x => x.ApprovedAmount == 0).WithMessage("Give the rejection reason.");
    }
}

public sealed class DecideClaimCommandHandler : IRequestHandler<DecideClaimCommand, ClaimDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public DecideClaimCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<ClaimDto> Handle(DecideClaimCommand r, CancellationToken ct)
    {
        var claim = await _db.InsuranceClaims.Include(c => c.Invoice).FirstOrDefaultAsync(c => c.Id == r.ClaimId, ct)
            ?? throw new NotFoundException("Claim not found.");
        if (claim.Status != ClaimStatus.Submitted)
            throw new InvalidOperationException("Only submitted claims can be decided.");
        if (r.ApprovedAmount > claim.ClaimedAmount)
            throw new InvalidOperationException("The approved amount cannot exceed the claimed amount.");

        claim.ApprovedAmount = Math.Round(r.ApprovedAmount, 2);
        claim.DecidedAt = _clock.UtcNow;
        claim.DecisionNote = r.Note?.Trim();
        claim.Status = r.ApprovedAmount == 0 ? ClaimStatus.Rejected
            : r.ApprovedAmount < claim.ClaimedAmount ? ClaimStatus.PartiallyApproved
            : ClaimStatus.Approved;

        // The patient now owes whatever the insurer did not approve.
        claim.Invoice.InsurerAmount = claim.ApprovedAmount.Value;
        InsuranceMath.RefreshStatus(claim.Invoice);

        await _db.SaveChangesAsync(ct);
        return await InsuranceMath.Project(_db, _db.InsuranceClaims.AsNoTracking().Where(c => c.Id == claim.Id), _clock.UtcNow).SingleAsync(ct);
    }
}

public sealed record RecordClaimPaymentCommand(int ClaimId, decimal Amount, string? Reference, DateTime? PaymentDate) : IRequest<ClaimDto>;

public sealed class RecordClaimPaymentCommandValidator : AbstractValidator<RecordClaimPaymentCommand>
{
    public RecordClaimPaymentCommandValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reference).MaximumLength(200);
    }
}

public sealed class RecordClaimPaymentCommandHandler : IRequestHandler<RecordClaimPaymentCommand, ClaimDto>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public RecordClaimPaymentCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<ClaimDto> Handle(RecordClaimPaymentCommand r, CancellationToken ct)
    {
        var claim = await _db.InsuranceClaims.Include(c => c.Invoice).FirstOrDefaultAsync(c => c.Id == r.ClaimId, ct)
            ?? throw new NotFoundException("Claim not found.");
        if (claim.Status is not (ClaimStatus.Approved or ClaimStatus.PartiallyApproved))
            throw new InvalidOperationException("Payments can only be recorded for approved claims.");
        var outstanding = (claim.ApprovedAmount ?? 0) - claim.PaidAmount;
        if (r.Amount > outstanding)
            throw new InvalidOperationException($"The insurer owes {outstanding:0.00} on this claim.");

        var now = _clock.UtcNow;
        await HrmsH.Application.Billing.Payments.PaymentRules.EnsureOpenDayAsync(_db, r.PaymentDate ?? now, claim.Invoice.FacilityId, _clock, ct);
        InsuranceMath.ApplyClaimPayment(_db, claim, r.Amount, r.Reference, r.PaymentDate ?? now, now);

        await _db.SaveChangesAsync(ct);
        return await InsuranceMath.Project(_db, _db.InsuranceClaims.AsNoTracking().Where(c => c.Id == claim.Id), now).SingleAsync(ct);
    }
}

// ============================== Remittance (one transfer, many claims) ==============================

public sealed record RemittanceAllocation(int ClaimId, decimal Amount);

/// <summary>
/// One bank transfer from an insurer covering several claims. With explicit allocations each claim gets the given
/// amount; without, the total is spread over the insurer's approved claims oldest decision first.
/// </summary>
public sealed record RecordRemittanceCommand(int InsurerId, decimal TotalAmount, string Reference, DateTime? PaymentDate,
    IReadOnlyList<RemittanceAllocation>? Allocations) : IRequest<RemittanceResult>;

public sealed record RemittanceResult(decimal Allocated, decimal Unallocated, int ClaimsTouched, int ClaimsPaid);

public sealed class RecordRemittanceCommandValidator : AbstractValidator<RecordRemittanceCommand>
{
    public RecordRemittanceCommandValidator()
    {
        RuleFor(x => x.TotalAmount).GreaterThan(0);
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(200);
        RuleForEach(x => x.Allocations).ChildRules(a => a.RuleFor(x => x.Amount).GreaterThan(0));
        RuleFor(x => x).Must(x => x.Allocations is null || x.Allocations.Count == 0 || x.Allocations.Sum(a => a.Amount) <= x.TotalAmount)
            .WithMessage("Allocations exceed the transfer amount.");
    }
}

public sealed class RecordRemittanceCommandHandler : IRequestHandler<RecordRemittanceCommand, RemittanceResult>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;

    public RecordRemittanceCommandHandler(IHrmsDbContext db, IDateTime clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<RemittanceResult> Handle(RecordRemittanceCommand r, CancellationToken ct)
    {
        var open = await _db.InsuranceClaims.Include(c => c.Invoice)
            .Where(c => c.InsurerId == r.InsurerId &&
                        (c.Status == ClaimStatus.Approved || c.Status == ClaimStatus.PartiallyApproved))
            .OrderBy(c => c.DecidedAt).ThenBy(c => c.Id)
            .ToListAsync(ct);

        var plan = new List<(InsuranceClaim Claim, decimal Amount)>();
        if (r.Allocations is { Count: > 0 })
        {
            foreach (var a in r.Allocations)
            {
                var claim = open.FirstOrDefault(c => c.Id == a.ClaimId)
                    ?? throw new InvalidOperationException($"Claim {a.ClaimId} is not an approved, unpaid claim of this insurer.");
                if (a.Amount > (claim.ApprovedAmount ?? 0) - claim.PaidAmount)
                    throw new InvalidOperationException($"Claim {claim.ClaimNumber}: the insurer owes {(claim.ApprovedAmount ?? 0) - claim.PaidAmount:0.00}.");
                plan.Add((claim, a.Amount));
            }
        }
        else
        {
            var left = r.TotalAmount;
            foreach (var claim in open)
            {
                if (left <= 0)
                    break;
                var owed = (claim.ApprovedAmount ?? 0) - claim.PaidAmount;
                if (owed <= 0)
                    continue;
                var take = Math.Min(owed, left);
                plan.Add((claim, take));
                left -= take;
            }
        }

        var now = _clock.UtcNow;
        foreach (var facilityId in plan.Select(p => p.Claim.Invoice.FacilityId).Distinct().ToList())
            await HrmsH.Application.Billing.Payments.PaymentRules.EnsureOpenDayAsync(_db, r.PaymentDate ?? now, facilityId, _clock, ct);
        foreach (var (claim, amount) in plan)
            InsuranceMath.ApplyClaimPayment(_db, claim, amount, r.Reference, r.PaymentDate ?? now, now);
        await _db.SaveChangesAsync(ct);

        var allocated = plan.Sum(p => p.Amount);
        return new RemittanceResult(allocated, r.TotalAmount - allocated, plan.Count, plan.Count(p => p.Claim.Status == ClaimStatus.Paid));
    }
}

// ============================== Export ==============================

/// <summary>CSV of claims (e.g. all submitted claims of one insurer) for sending to the insurer or importing into Excel.</summary>
public sealed record ExportClaimsQuery(int? InsurerId, ClaimStatus? Status) : IRequest<(string FileName, byte[] Content)>;

public sealed class ExportClaimsQueryHandler : IRequestHandler<ExportClaimsQuery, (string FileName, byte[] Content)>
{
    private readonly IMediator _mediator;
    private readonly IDateTime _clock;

    public ExportClaimsQueryHandler(IMediator mediator, IDateTime clock)
    {
        _mediator = mediator;
        _clock = clock;
    }

    public async Task<(string FileName, byte[] Content)> Handle(ExportClaimsQuery r, CancellationToken ct)
    {
        var claims = await _mediator.Send(new GetClaimsQuery(r.Status, r.InsurerId, false, 1, 200), ct);
        var inv = CultureInfo.InvariantCulture;
        static string Esc(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";

        var sb = new StringBuilder();
        sb.AppendLine("ClaimNumber;Insurer;PolicyNumber;Patient;Invoice;Claimed;Approved;Paid;Status;Submitted");
        foreach (var c in claims.Items)
        {
            sb.Append(Esc(c.ClaimNumber)).Append(';').Append(Esc(c.InsurerName)).Append(';').Append(Esc(c.PolicyNumber)).Append(';')
              .Append(Esc(c.PatientName)).Append(';').Append(Esc(c.InvoiceNumber)).Append(';')
              .Append(c.ClaimedAmount.ToString("0.00", inv)).Append(';')
              .Append(c.ApprovedAmount?.ToString("0.00", inv) ?? "").Append(';')
              .Append(c.PaidAmount.ToString("0.00", inv)).Append(';')
              .Append(c.Status).Append(';')
              .Append(c.SubmittedAt?.ToString("yyyy-MM-dd") ?? "").AppendLine();
        }

        // UTF-8 with BOM so Excel shows Albanian characters correctly.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return ($"claims-{_clock.UtcNow:yyyyMMdd}.csv", bytes);
    }
}
