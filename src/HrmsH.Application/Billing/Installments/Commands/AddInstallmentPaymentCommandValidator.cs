using FluentValidation;
using HrmsH.Application.Billing.Payments;
using HrmsH.Application.Common.Validation;

namespace HrmsH.Application.Billing.Installments.Commands;

public sealed class AddInstallmentPaymentCommandValidator : AbstractValidator<AddInstallmentPaymentCommand>
{
    public AddInstallmentPaymentCommandValidator()
    {
        RuleFor(x => x.InstallmentItemId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0).ValidMoney();
        RuleFor(x => x.PaymentDate).NotInFuture();
        RuleFor(x => x.Method).Must(PaymentRules.IsPatientMethod).WithMessage("Choose how the patient pays: cash, card, POS or bank transfer.");
        RuleFor(x => x.Reference).NotEmpty().When(x => PaymentRules.NeedsReference(x.Method)).WithMessage("Write the reference number of the bank transfer.");
        RuleFor(x => x.Reference).MaximumLength(200);
    }
}
