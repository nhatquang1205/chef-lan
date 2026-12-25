using ChefLan.Commons.Money;
using ChefLan.Logic.Abstractions.Validation;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Mapping;
using ChefLan.Logic.Stock.Services;
using FluentValidation;

namespace ChefLan.Logic.Stock.Validators;

internal static class StockValidatorExtensions
{
    /// <summary>Required, and at most <paramref name="maximum"/> characters once trimmed.</summary>
    public static IRuleBuilderOptions<T, string> RequiredText<T>(this IRuleBuilder<T, string> rule, int maximum) =>
        rule.NotEmpty()
            .Must(value => value is null || value.Trim().Length <= maximum)
            .WithMessage($"'{{PropertyName}}' must be {maximum} characters or fewer.");
}

internal sealed class ProductCategoryRequestValidator : AbstractValidator<ProductCategoryRequest>
{
    public ProductCategoryRequestValidator()
    {
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
    }
}

internal sealed class ProductRequestValidator : AbstractValidator<ProductRequest>
{
    public ProductRequestValidator()
    {
        RuleFor(x => x.Code)
            .Must(code => ProductCodes.Normalize(code) is not { } normalized || ProductCodes.IsValid(normalized))
            .WithMessage("'Code' may hold up to 40 letters A-Z, digits, '.', '_' and '-'.");

        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Unit).RequiredText(30);

        // Postgres numeric(12,0) rounds a fraction instead of rejecting it.
        RuleFor(x => x.SalePriceVnd)
            .Must(Vnd.IsValid).WithMessage("'Sale Price Vnd' must be a whole, non-negative number of dong.")
            .LessThan(1_000_000_000_000m);

        RuleFor(x => x.ShelfLifeDays).GreaterThan(0).When(x => x.ShelfLifeDays is not null);
        RuleFor(x => x.ImageUrl).MaximumLength(1000).MustBeHttpUrl();
    }
}

internal sealed class ShiftRequestValidator : AbstractValidator<ShiftRequest>
{
    public ShiftRequestValidator()
    {
        RuleFor(x => x.Name).RequiredText(200);

        RuleFor(x => x.StartTime)
            .Must(value => StockMappings.TryParseTime(value, out _))
            .WithMessage("'Start Time' must be a time as HH:mm.");

        RuleFor(x => x.EndTime)
            .Must(value => StockMappings.TryParseTime(value, out _))
            .WithMessage("'End Time' must be a time as HH:mm.");

        RuleFor(x => x.EndTime)
            .Must((request, value) => !StockMappings.TryParseTime(request.StartTime, out var start)
                || !StockMappings.TryParseTime(value, out var end)
                || end > start)
            .WithMessage("'End Time' must be after 'Start Time', on the same day.");
    }
}
