using FluentValidation;
using HrmsH.Application.Common.Validation;

namespace HrmsH.Application.Pharmacy.Stock.Commands;

public sealed class CreateStockBatchCommandValidator : AbstractValidator<CreateStockBatchCommand>
{
    public CreateStockBatchCommandValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.Quantity).InclusiveBetween(0, 1_000_000);
        RuleFor(x => x.BatchNumber).MaximumLength(100);
        RuleFor(x => x.UnitCost).InclusiveBetween(0, MoneyRules.Max).When(x => x.UnitCost != null);
        RuleFor(x => x.ExpiryDate).Must(d => d is null || d.Value.Date >= DateTime.UtcNow.Date)
            .WithMessage("Expired goods cannot be received into stock.");
    }
}
