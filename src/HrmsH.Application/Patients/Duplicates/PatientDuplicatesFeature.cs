using System.Linq.Expressions;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Portal;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Duplicates;

public sealed record DuplicatePatientDto(
    int Id, string MedicalRecordNumber, string FullName, DateTime? DateOfBirth, Gender Gender, string? Phone, string? Email,
    int VisitCount, DateTime? LastVisitAt, DateTime CreatedAt);

public sealed record DuplicatePairDto(DuplicatePatientDto A, DuplicatePatientDto B, DuplicateReason Reason, DuplicateConfidence Confidence);

public sealed record PossibleDuplicateDto(DuplicatePatientDto Patient, DuplicateReason Reason, DuplicateConfidence Confidence);

public sealed record MergePatientsResultDto(int KeptPatientId, string MedicalRecordNumber, string MergedMedicalRecordNumber, int RecordsMoved);

internal static class DuplicateData
{
    public static async Task<Dictionary<int, DuplicatePatientDto>> SummariesAsync(IHrmsDbContext db, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var visits = await db.Visits.AsNoTracking().Where(v => ids.Contains(v.PatientId))
            .GroupBy(v => v.PatientId)
            .Select(g => new { PatientId = g.Key, Count = g.Count(), Last = g.Max(v => (DateTime?)v.VisitDate) })
            .ToDictionaryAsync(x => x.PatientId, ct);
        return await db.Patients.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.MedicalRecordNumber, p.FullName, p.DateOfBirth, p.Gender, p.Phone, p.Email, p.CreatedAt })
            .ToDictionaryAsync(p => p.Id, p => new DuplicatePatientDto(p.Id, p.MedicalRecordNumber, p.FullName, p.DateOfBirth, p.Gender, p.Phone, p.Email,
                visits.TryGetValue(p.Id, out var v) ? v.Count : 0, visits.TryGetValue(p.Id, out var w) ? w.Last : null, p.CreatedAt), ct);
    }
}

// ───────────────────────────── queries ─────────────────────────────

/// <summary>Pairs of patient records of the current hospital that look like the same person, strongest first.</summary>
public sealed record GetDuplicatePatientsQuery(int Max = 200) : IRequest<IReadOnlyList<DuplicatePairDto>>;

public sealed class GetDuplicatePatientsQueryHandler : IRequestHandler<GetDuplicatePatientsQuery, IReadOnlyList<DuplicatePairDto>>
{
    private readonly IHrmsDbContext _db;
    public GetDuplicatePatientsQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<DuplicatePairDto>> Handle(GetDuplicatePatientsQuery r, CancellationToken ct)
    {
        var rows = await _db.Patients.AsNoTracking()
            .Select(p => new { p.Id, p.FullName, p.Phone, p.Email, p.DateOfBirth })
            .ToListAsync(ct);
        var candidates = rows.Select(p => PatientMatching.Candidate.From(p.Id, p.FullName, p.Phone, p.Email, p.DateOfBirth)).ToList();

        var dismissed = (await _db.PatientDuplicateDismissals.AsNoTracking().Select(d => new { d.PatientIdA, d.PatientIdB }).ToListAsync(ct))
            .Select(d => (d.PatientIdA, d.PatientIdB)).ToHashSet();

        var pairs = PatientMatching.FindPairs(candidates)
            .Where(p => !dismissed.Contains((p.A, p.B)))
            .OrderBy(p => p.Reason).ThenByDescending(p => p.B)
            .Take(Math.Clamp(r.Max, 1, 500))
            .ToList();

        var summaries = await DuplicateData.SummariesAsync(_db, pairs.SelectMany(p => new[] { p.A, p.B }).Distinct().ToList(), ct);
        return pairs.Where(p => summaries.ContainsKey(p.A) && summaries.ContainsKey(p.B))
            .Select(p => new DuplicatePairDto(summaries[p.A], summaries[p.B], p.Reason, PatientMatching.ConfidenceOf(p.Reason)))
            .ToList();
    }
}

/// <summary>Existing patients that match what is being typed in the registration form (warns before a duplicate is created).</summary>
public sealed record CheckPossibleDuplicatesQuery(string? FullName, DateTime? DateOfBirth, string? Phone, string? Email, int? ExcludePatientId = null)
    : IRequest<IReadOnlyList<PossibleDuplicateDto>>;

public sealed class CheckPossibleDuplicatesQueryHandler : IRequestHandler<CheckPossibleDuplicatesQuery, IReadOnlyList<PossibleDuplicateDto>>
{
    private readonly IHrmsDbContext _db;
    public CheckPossibleDuplicatesQueryHandler(IHrmsDbContext db) => _db = db;

    public async Task<IReadOnlyList<PossibleDuplicateDto>> Handle(CheckPossibleDuplicatesQuery r, CancellationToken ct)
    {
        var probe = PatientMatching.Candidate.From(0, r.FullName, r.Phone, r.Email, r.DateOfBirth);
        if (probe.NameKey is null && probe.PhoneKey is null && probe.EmailKey is null) return [];

        // Narrow in SQL by the cheapest selective criteria, then apply the exact rules in memory.
        var words = probe.NameKey?.Split(' ') ?? [];
        var longest = words.OrderByDescending(w => w.Length).FirstOrDefault();
        var phoneTail = probe.PhoneKey?[^6..];
        var email = probe.EmailKey;
        var dob = r.DateOfBirth?.Date;
        var query = _db.Patients.AsNoTracking().Where(p => p.Id != (r.ExcludePatientId ?? 0));
        query = query.Where(p =>
            (longest != null && p.FullName.Contains(longest)) ||
            (phoneTail != null && p.Phone != null && p.Phone.Contains(phoneTail)) ||
            (email != null && p.Email != null && p.Email == email) ||
            (dob != null && p.DateOfBirth == dob));
        var rows = await query.Select(p => new { p.Id, p.FullName, p.Phone, p.Email, p.DateOfBirth }).Take(2000).ToListAsync(ct);

        var matches = rows
            .Select(p => (p.Id, Reason: PatientMatching.Compare(probe, PatientMatching.Candidate.From(p.Id, p.FullName, p.Phone, p.Email, p.DateOfBirth))))
            .Where(x => x.Reason.HasValue)
            .OrderBy(x => x.Reason).Take(5)
            .ToList();
        var summaries = await DuplicateData.SummariesAsync(_db, matches.Select(m => m.Id).ToList(), ct);
        return matches.Where(m => summaries.ContainsKey(m.Id))
            .Select(m => new PossibleDuplicateDto(summaries[m.Id], m.Reason!.Value, PatientMatching.ConfidenceOf(m.Reason.Value)))
            .ToList();
    }
}

// ───────────────────────────── commands ─────────────────────────────

/// <summary>Marks two records as different people so they are no longer suggested.</summary>
public sealed record DismissDuplicateCommand(int PatientIdA, int PatientIdB) : IRequest;

public sealed class DismissDuplicateCommandHandler : IRequestHandler<DismissDuplicateCommand>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    public DismissDuplicateCommandHandler(IHrmsDbContext db, ICurrentUserService user) { _db = db; _user = user; }

    public async Task Handle(DismissDuplicateCommand r, CancellationToken ct)
    {
        var (a, b) = r.PatientIdA < r.PatientIdB ? (r.PatientIdA, r.PatientIdB) : (r.PatientIdB, r.PatientIdA);
        if (a == b) throw new InvalidOperationException(Tr.T("Choose two different patients."));
        var patients = await _db.Patients.Where(p => p.Id == a || p.Id == b).Select(p => new { p.Id, p.HospitalId }).ToListAsync(ct);
        if (patients.Count != 2) throw new NotFoundException(Tr.T("Patient not found."));
        if (await _db.PatientDuplicateDismissals.AnyAsync(d => d.PatientIdA == a && d.PatientIdB == b, ct)) return;
        _db.PatientDuplicateDismissals.Add(new PatientDuplicateDismissal
        {
            HospitalId = patients[0].HospitalId, PatientIdA = a, PatientIdB = b, DismissedBy = _user.UserName
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Moves everything of <see cref="MergePatientId"/> (visits, appointments, invoices, lab orders, documents, allergies…) to
/// <see cref="KeepPatientId"/>, fills empty fields of the kept record and soft-deletes the merged one. Audit history keeps its original ids.
/// </summary>
public sealed record MergePatientsCommand(int KeepPatientId, int MergePatientId) : IRequest<MergePatientsResultDto>;

public sealed class MergePatientsCommandHandler : IRequestHandler<MergePatientsCommand, MergePatientsResultDto>
{
    private readonly IHrmsDbContext _db;
    private readonly ICurrentUserService _user;
    private readonly IPortalAccountService _portal;
    private readonly IDateTime _clock;

    public MergePatientsCommandHandler(IHrmsDbContext db, ICurrentUserService user, IPortalAccountService portal, IDateTime clock)
    {
        _db = db; _user = user; _portal = portal; _clock = clock;
    }

    public async Task<MergePatientsResultDto> Handle(MergePatientsCommand r, CancellationToken ct)
    {
        if (r.KeepPatientId == r.MergePatientId) throw new InvalidOperationException(Tr.T("Choose two different patients."));
        var keep = await _db.Patients.FirstOrDefaultAsync(p => p.Id == r.KeepPatientId, ct) ?? throw new NotFoundException(Tr.T("Patient not found."));
        var merge = await _db.Patients.FirstOrDefaultAsync(p => p.Id == r.MergePatientId, ct) ?? throw new NotFoundException(Tr.T("Patient not found."));
        if (keep.HospitalId != merge.HospitalId) throw new InvalidOperationException(Tr.T("Patients of different hospitals cannot be merged."));

        var keepAccount = await _portal.FindByPatientAsync(keep.Id, ct);
        var mergeAccount = await _portal.FindByPatientAsync(merge.Id, ct);
        if (keepAccount is not null && mergeAccount is not null)
            throw new InvalidOperationException(Tr.T("Both records have a patient portal account. Revoke one of them before merging."));

        int from = merge.Id, to = keep.Id, moved = 0;
        moved += await MoveAsync(_db.Visits, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.AppointmentWaitlist, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.Appointments, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.Prescriptions, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.Invoices, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.InstallmentPlans, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.LaboratoryOrders, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.MedicalCertificates, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.Referrals, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.VitalSigns, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.Admissions, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.PatientInsurances, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.InsuranceClaims, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.QueueTickets, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.OutboundMessages, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MoveAsync(_db.PatientPortalInvitations, x => x.PatientId == from, x => x.PatientId = to, ct);
        moved += await MergeAllergiesAsync(from, to, ct);

        FillEmpty(keep, merge);
        merge.IsDeleted = true;
        var dismissals = await _db.PatientDuplicateDismissals
            .Where(d => d.PatientIdA == from || d.PatientIdB == from).ToListAsync(ct);
        _db.PatientDuplicateDismissals.RemoveRange(dismissals);

        _db.AuditLogs.Add(new AuditLog
        {
            EntityType = nameof(Patient), EntityId = keep.Id, Action = "Merged", PatientId = keep.Id,
            UserName = _user.UserName, UserIdInt = _user.UserId,
            Description = Tr.F("Record {0} ({1}) merged into {2}; {3} records moved.", merge.MedicalRecordNumber, merge.FullName, keep.MedicalRecordNumber, moved)
        });
        await _db.SaveChangesAsync(ct);

        if (mergeAccount is not null) await _portal.RelinkAsync(from, to, ct);

        return new MergePatientsResultDto(keep.Id, keep.MedicalRecordNumber, merge.MedicalRecordNumber, moved);
    }

    /// <summary>Includes soft-deleted rows so nothing is left pointing at the merged record.</summary>
    private static async Task<int> MoveAsync<T>(DbSet<T> set, Expression<Func<T, bool>> belongs, Action<T> reassign, CancellationToken ct) where T : BaseEntity
    {
        var rows = await set.IgnoreQueryFilters().Where(belongs).ToListAsync(ct);
        foreach (var row in rows) reassign(row);
        return rows.Count;
    }

    /// <summary>Allergies move too; one already recorded on the kept record keeps the stronger severity and the other copy is removed.</summary>
    private async Task<int> MergeAllergiesAsync(int from, int to, CancellationToken ct)
    {
        var keepAllergies = await _db.PatientAllergies.Where(a => a.PatientId == to).ToListAsync(ct);
        var moving = await _db.PatientAllergies.IgnoreQueryFilters().Where(a => a.PatientId == from).ToListAsync(ct);
        foreach (var a in moving)
        {
            var same = a.IsDeleted ? null : keepAllergies.FirstOrDefault(k => AllergyRules.Key(k.Substance) == AllergyRules.Key(a.Substance));
            if (same is null) { a.PatientId = to; continue; }
            if (a.Severity > same.Severity) same.Severity = a.Severity;
            same.IsActive |= a.IsActive;
            same.Reaction ??= a.Reaction;
            a.PatientId = to;
            a.IsDeleted = true;
        }
        return moving.Count;
    }

    private static void FillEmpty(Patient keep, Patient merge)
    {
        keep.DateOfBirth ??= merge.DateOfBirth;
        if (keep.Gender == default) keep.Gender = merge.Gender;
        keep.Phone = Pick(keep.Phone, merge.Phone);
        keep.Email = Pick(keep.Email, merge.Email);
        keep.Address = Pick(keep.Address, merge.Address);
        keep.BloodGroup = Pick(keep.BloodGroup, merge.BloodGroup);
        keep.ParentGuardianName = Pick(keep.ParentGuardianName, merge.ParentGuardianName);
        keep.ChronicConditions = Join(keep.ChronicConditions, merge.ChronicConditions);
        keep.Allergies = Join(keep.Allergies, merge.Allergies);
        keep.PediatricMtl ??= merge.PediatricMtl;
        keep.PediatricGjtl ??= merge.PediatricGjtl;
        keep.PediatricPkl ??= merge.PediatricPkl;
        keep.PriorLiveBirth ??= merge.PriorLiveBirth;
        keep.PriorAbortion ??= merge.PriorAbortion;
    }

    private static string? Pick(string? keep, string? other) => string.IsNullOrWhiteSpace(keep) ? other : keep;

    /// <summary>Free-text lists of both records, without repeating what the kept one already says.</summary>
    private static string? Join(string? keep, string? other)
    {
        if (string.IsNullOrWhiteSpace(other)) return keep;
        if (string.IsNullOrWhiteSpace(keep)) return other;
        return keep.Contains(other.Trim(), StringComparison.OrdinalIgnoreCase) ? keep : $"{keep.TrimEnd(' ', ',', ';')}; {other.Trim()}";
    }
}
