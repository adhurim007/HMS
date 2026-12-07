using FluentValidation;

namespace HrmsH.Application.Common.Validation;

public static class MoneyRules
{
    public const decimal Max = 1_000_000m;

    public static IRuleBuilderOptions<T, decimal> ValidMoney<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.InclusiveBetween(0, Max)
            .Must(v => decimal.Round(v, 2) == v).WithMessage("The amount can have at most two decimals.");

    /// <summary>Dates may be a day ahead of the server's UTC date, never more.</summary>
    public static IRuleBuilderOptions<T, DateTime?> NotInFuture<T>(this IRuleBuilder<T, DateTime?> rule) =>
        rule.Must(d => d is null || d.Value.Date <= DateTime.UtcNow.Date.AddDays(1)).WithMessage("The date cannot be in the future.");
}
