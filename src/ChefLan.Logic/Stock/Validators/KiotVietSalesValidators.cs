using ChefLan.Commons.Time;
using ChefLan.Logic.Stock.Contracts;
using FluentValidation;

namespace ChefLan.Logic.Stock.Validators;

internal sealed class KiotVietSalesQueryValidator : AbstractValidator<KiotVietSalesQuery>
{
    private const int MaximumDays = 366;

    public KiotVietSalesQueryValidator(IClock clock)
    {
        RuleFor(x => x.To)
            .Must((query, _) =>
            {
                var today = StockTime.Today(clock);
                var (from, to) = (query.From ?? today, query.To ?? today);

                return to >= from && to.DayNumber - from.DayNumber < MaximumDays;
            })
            .WithMessage($"'To' must be on or after 'From', and the range at most {MaximumDays} days.");

        // Over more than one day the start is always before the end.
        RuleFor(x => x.ToTime)
            .Must((query, toTime) => (query.FromTime ?? TimeOnly.MinValue) < toTime)
            .When(x => x.ToTime is not null
                && (x.From ?? StockTime.Today(clock)) == (x.To ?? StockTime.Today(clock)))
            .WithMessage("The start of the span must be before its end.");

        RuleFor(x => x.Uncategorized)
            .Must((query, uncategorized) => query.CategoryId is null || uncategorized != true)
            .WithMessage("Choose a category or the uncategorized items, not both.");

        RuleFor(x => x.Q).MaximumLength(200);
    }
}
