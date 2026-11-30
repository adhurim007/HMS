using FluentValidation;

namespace HrmsH.Application.Pharmacy.Purchases.Commands;

public sealed class CreatePurchaseInvoiceCommandValidator
    : AbstractValidator<CreatePurchaseInvoiceCommand>
{
    public CreatePurchaseInvoiceCommandValidator()
    {
        RuleFor(x => x.PaidAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x).Must(x => x.PaidAmount <= x.Items.Sum(i => i.UnitPurchasePrice * i.Quantity))
            .When(x => x.Items is { Count: > 0 })
            .WithMessage("Paid amount cannot exceed the invoice total.");
        RuleFor(x => x.Items).NotNull().NotEmpty();

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0);
            item.RuleFor(i => i.Quantity).GreaterThan(0);
            item.RuleFor(i => i.UnitPurchasePrice).GreaterThanOrEqualTo(0);
            item.RuleFor(i => i.ExpiryDate).NotEmpty()
                .Must(d => d.Date > DateTime.UtcNow.Date).WithMessage("Expired goods cannot be received into stock.");
        });
    }
}

