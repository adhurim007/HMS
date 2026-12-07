using FluentValidation;
using HrmsH.Domain.Pharmacy;

namespace HrmsH.Application.Pharmacy.Stock.Commands;

public sealed class RecordStockMovementCommandValidator : AbstractValidator<RecordStockMovementCommand>
{
    public RecordStockMovementCommandValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.Quantity).InclusiveBetween(1, 1_000_000);
        RuleFor(x => x.Reason).MaximumLength(500);
        // Transfers, supplier returns and write-offs have their own documents; recorded here they would add stock instead of removing it.
        RuleFor(x => x.Type).Must(t => t is StockMovementType.Purchase or StockMovementType.Adjustment or StockMovementType.Sale or StockMovementType.Return)
            .WithMessage("Use the transfers or the returns and write-offs page for this kind of movement.");
    }
}
