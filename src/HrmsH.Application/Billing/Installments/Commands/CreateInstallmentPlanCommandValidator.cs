using FluentValidation;
using HrmsH.Application.Common.Validation;

namespace HrmsH.Application.Billing.Installments.Commands;

public sealed class CreateInstallmentPlanCommandValidator : AbstractValidator<CreateInstallmentPlanCommand>
{
    public CreateInstallmentPlanCommandValidator()
    {
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.Items).NotEmpty();
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(x => x.Amount).GreaterThan(0).ValidMoney();
        });
        RuleFor(x => x).Must(x => x.StartDate is not { } start || x.Items is null || x.Items.All(i => i.DueDate.Date >= start.Date))
            .WithMessage("A due date cannot be before the start of the plan.");
    }
}
