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

        RuleFor(x => x.Q).MaximumLength(200);
    }
}
