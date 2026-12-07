using FluentValidation;
using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Billing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Billing.Installments.Commands;

/// <summary>Ends an installment plan. What was paid stays paid; the rest is owed on the invoice as usual.</summary>
public sealed record CancelInstallmentPlanCommand(int PlanId, string Reason) : IRequest<Unit>;

public sealed class CancelInstallmentPlanCommandValidator : AbstractValidator<CancelInstallmentPlanCommand>
{
    public CancelInstallmentPlanCommandValidator()
    {
        RuleFor(x => x.PlanId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Write why the installment plan is cancelled.").MaximumLength(300);
    }
}

public sealed class CancelInstallmentPlanCommandHandler(IHrmsDbContext db, ICurrentUserService user) : IRequestHandler<CancelInstallmentPlanCommand, Unit>
{
    public async Task<Unit> Handle(CancelInstallmentPlanCommand r, CancellationToken ct)
    {
        var plan = await db.InstallmentPlans.FirstOrDefaultAsync(p => p.Id == r.PlanId, ct) ?? throw new NotFoundException("Installment plan not found.");
        // Through the invoice, so the hospital filter applies.
        if (!await db.Invoices.AnyAsync(i => i.Id == plan.InvoiceId, ct)) throw new NotFoundException("Installment plan not found.");
        if (plan.Status != InstallmentPlanStatus.Active) throw new InvalidOperationException("Only an active installment plan can be cancelled.");
        plan.Status = InstallmentPlanStatus.Cancelled;
        db.AuditLogs.Add(new AuditLog
        {
            EntityType = "InstallmentPlan", EntityId = plan.Id, Action = "InstallmentPlanCancelled", UserName = user.UserName, UserIdInt = user.UserId,
            Description = r.Reason.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
