using FluentValidation;

namespace HrmsH.Application.Pharmacy.Products.Commands;

public sealed class UpdateProductCommandValidator : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductCommandValidator()
    {
        RuleFor(x => x.Barcode).MaximumLength(64).Matches(@"^\s*[0-9A-Za-z.\-]*\s*$").When(x => !string.IsNullOrWhiteSpace(x.Barcode))
            .WithMessage("The barcode may contain only letters, digits, dashes and dots.");
        RuleFor(x => x.ReorderLevel).GreaterThanOrEqualTo(0).When(x => x.ReorderLevel.HasValue);
        RuleFor(x => x.DefaultSalePrice).GreaterThanOrEqualTo(0).When(x => x.DefaultSalePrice.HasValue);
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DefaultSalePrice).GreaterThanOrEqualTo(0).When(x => x.DefaultSalePrice.HasValue);
    }
}
