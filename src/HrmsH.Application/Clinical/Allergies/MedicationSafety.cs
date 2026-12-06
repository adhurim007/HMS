using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Clinical.Allergies;

/// <summary>One interaction, worded for the screen ("Ibuprofen 400mg + Warfarin 5mg (aktuale): rrezik i shtuar gjakderdhjeje").</summary>
public sealed record DrugInteractionDto(
    int ProductId, string Medicine, string OtherMedicine, bool OtherIsCurrentTherapy, InteractionSeverity Severity, string Effect,
    bool NeedsReason, string Message);

/// <summary>Allergy conflicts and interactions of the medicines about to be prescribed, dispensed or sold to a patient.</summary>
public sealed record MedicationSafetyReport(IReadOnlyList<AllergyConflictDto> AllergyConflicts, IReadOnlyList<DrugInteractionDto> Interactions)
{
    public static readonly MedicationSafetyReport Empty = new([], []);

    /// <summary>Going ahead needs a written reason: any allergy conflict, or a Major / Contraindicated interaction.</summary>
    public bool NeedsReason => AllergyConflicts.Count > 0 || Interactions.Any(i => i.NeedsReason);
    public bool HasFindings => AllergyConflicts.Count > 0 || Interactions.Count > 0;
}

public static class MedicationSafety
{
    /// <summary>Prescriptions of the last <see cref="CurrentTherapyDays"/> days count as the patient's current therapy.</summary>
    public const int CurrentTherapyDays = 30;

    /// <param name="excludePrescriptionId">The prescription being saved or dispensed, so it is not compared with itself.</param>
    public static async Task<MedicationSafetyReport> CheckAsync(IHrmsDbContext db, DateTime utcNow, int patientId,
        IReadOnlyCollection<int> productIds, int? excludePrescriptionId, CancellationToken ct)
    {
        if (productIds.Count == 0) return MedicationSafetyReport.Empty;

        var allergies = await AllergyCheck.ForProductsAsync(db, patientId, productIds, ct);

        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.GenericName }).ToListAsync(ct);

        var since = utcNow.AddDays(-CurrentTherapyDays);
        var fromPrescriptions = await db.PrescriptionItems.AsNoTracking()
            .Where(i => i.Prescription.PatientId == patientId && i.Prescription.Status != PrescriptionStatus.Cancelled
                        && i.Prescription.CreatedAt >= since && i.PrescriptionId != (excludePrescriptionId ?? 0))
            .Select(i => new
            {
                Name = i.ProductName,
                Generic = db.Products.Where(p => p.Id == i.ProductId).Select(p => p.GenericName).FirstOrDefault()
            })
            .ToListAsync(ct);
        var fromWard = await db.MedicationOrders.AsNoTracking()
            .Where(o => o.Admission.PatientId == patientId && o.Status == MedicationOrderStatus.Active && o.Admission.DischargedAt == null)
            .Select(o => new
            {
                Name = o.DrugName,
                Generic = db.Products.Where(p => p.Id == o.ProductId).Select(p => p.GenericName).FirstOrDefault()
            })
            .ToListAsync(ct);

        var current = fromPrescriptions.Concat(fromWard).Select(x => (x.Name, (string?)x.Generic));
        var interactions = DrugInteractionRules.Check(products.Select(p => (p.Id, p.Name, p.GenericName)), current)
            .Select(i => new DrugInteractionDto(i.ProductA, i.MedicineA, i.MedicineB, i.BIsCurrentTherapy, i.Severity, i.Effect,
                DrugInteractionRules.NeedsReason(i.Severity), Describe(i)))
            .ToList();

        return new MedicationSafetyReport(allergies, interactions);
    }

    public static string Describe(DrugInteraction i)
    {
        var other = i.BIsCurrentTherapy ? Tr.F("{0} (current therapy)", i.MedicineB) : i.MedicineB;
        var severity = i.Severity switch
        {
            InteractionSeverity.Contraindicated => Tr.T("contraindicated"),
            InteractionSeverity.Major => Tr.T("major interaction"),
            _ => Tr.T("moderate interaction"),
        };
        return $"{i.MedicineA} + {other}: {i.Effect} ({severity})";
    }

    /// <summary>
    /// Refuses (409 with the findings) when a reason is needed and none was given; otherwise records who went ahead and why.
    /// Call before saving.
    /// </summary>
    public static void RequireReasonOrRecord(IHrmsDbContext db, ICurrentUserService user, MedicationSafetyReport report, string? reason,
        int patientId, string entityType, int entityId)
    {
        if (!report.NeedsReason) return;
        if (string.IsNullOrWhiteSpace(reason)) throw new AllergyConflictException(report.AllergyConflicts, report.Interactions);

        var findings = report.AllergyConflicts.Select(c => c.Message)
            .Concat(report.Interactions.Where(i => i.NeedsReason).Select(i => i.Message));
        db.AuditLogs.Add(new AuditLog
        {
            EntityType = entityType,
            EntityId = entityId,
            Action = "MedicationSafetyOverride",
            UserName = user.UserName,
            UserIdInt = user.UserId,
            PatientId = patientId,
            Description = Truncate($"{reason.Trim()} — {string.Join("; ", findings)}", 2000),
        });
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}

// ───────────────────────────── live check ─────────────────────────────

public sealed record CheckMedicationSafetyQuery(int PatientId, IReadOnlyList<int> ProductIds, int? ExcludePrescriptionId)
    : IRequest<MedicationSafetyReport>;

public sealed class CheckMedicationSafetyQueryHandler : IRequestHandler<CheckMedicationSafetyQuery, MedicationSafetyReport>
{
    private readonly IHrmsDbContext _db;
    private readonly IDateTime _clock;
    public CheckMedicationSafetyQueryHandler(IHrmsDbContext db, IDateTime clock) { _db = db; _clock = clock; }

    public async Task<MedicationSafetyReport> Handle(CheckMedicationSafetyQuery r, CancellationToken ct)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == r.PatientId, ct)) throw new Common.Exceptions.NotFoundException("Patient not found.");
        return await MedicationSafety.CheckAsync(_db, _clock.UtcNow, r.PatientId, (r.ProductIds ?? []).Distinct().ToList(), r.ExcludePrescriptionId, ct);
    }
}
