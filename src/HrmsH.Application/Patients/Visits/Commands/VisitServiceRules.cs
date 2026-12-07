using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Patients;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Patients.Visits.Commands;

public sealed class VisitServiceInputValidator : AbstractValidator<VisitServiceInput>
{
    public VisitServiceInputValidator()
    {
        RuleFor(x => x.ServiceItemId).GreaterThan(0);
        RuleFor(x => x.Quantity).InclusiveBetween(1, 1000);
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).When(x => x.UnitPrice != null);
    }
}

internal static class VisitServiceRules
{
    /// <summary>
    /// Makes the visit's services match the input, line by line. A billed line is never changed or removed: replacing it
    /// with a fresh unbilled one would let the patient be charged twice.
    /// </summary>
    public static async Task ApplyAsync(IHrmsDbContext db, int visitId, IReadOnlyList<VisitServiceInput> inputs, CancellationToken ct)
    {
        var existing = await db.VisitServices.Where(s => s.VisitId == visitId).ToListAsync(ct);
        var ids = inputs.Select(i => i.ServiceItemId).Distinct().ToList();
        var prices = await db.ServiceItems.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Price, ct);

        var kept = new HashSet<int>();
        foreach (var input in inputs)
        {
            var line = input.Id is int id ? existing.FirstOrDefault(s => s.Id == id) : null;
            if (line is not null) kept.Add(line.Id);
            if (line is { IsBilled: true }) continue;
            if (!prices.TryGetValue(input.ServiceItemId, out var price))
                throw new NotFoundException(Tr.T("Service item not found."));

            if (line is null)
            {
                line = new VisitService { VisitId = visitId };
                db.VisitServices.Add(line);
            }
            line.ServiceItemId = input.ServiceItemId;
            line.Quantity = input.Quantity;
            line.UnitPrice = input.UnitPrice ?? price;
            line.Notes = input.Notes;
        }
        db.VisitServices.RemoveRange(existing.Where(s => !s.IsBilled && !kept.Contains(s.Id)));
        await db.SaveChangesAsync(ct);
    }
}
