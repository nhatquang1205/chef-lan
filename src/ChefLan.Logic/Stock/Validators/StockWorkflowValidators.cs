using ChefLan.Logic.Stock.Contracts;
using FluentValidation;

namespace ChefLan.Logic.Stock.Validators;

internal static class StockQuantities
{
    /// <summary>Far above anything a bakery counts; keeps sums inside an int.</summary>
    public const int Maximum = 1_000_000;

    public const int NoteLength = 500;

    public static IRuleBuilderOptions<T, TProperty> NoDuplicateProducts<T, TProperty>(
        this IRuleBuilder<T, TProperty> rule,
        Func<TProperty, IEnumerable<long>?> productIds) =>
        rule.Must(value => productIds(value) is not { } ids || ids.GroupBy(id => id).All(g => g.Count() == 1))
            .WithMessage("A product may appear only once.");
}

internal sealed class BatchRequestValidator : AbstractValidator<BatchRequest>
{
    public BatchRequestValidator()
    {
        RuleFor(x => x.Quantity).InclusiveBetween(1, StockQuantities.Maximum);
        RuleFor(x => x.Note).MaximumLength(StockQuantities.NoteLength);
    }
}

internal sealed class ApproveBatchRequestValidator : AbstractValidator<ApproveBatchRequest>
{
    public ApproveBatchRequestValidator()
    {
        RuleFor(x => x.Quantity).InclusiveBetween(0, StockQuantities.Maximum);
    }
}

internal sealed class TakeOverRequestValidator : AbstractValidator<TakeOverRequest>
{
    public TakeOverRequestValidator()
    {
        RuleFor(x => x.Counts).NoDuplicateProducts(counts => counts?.Where(c => c is not null).Select(c => c.ProductId));

        RuleForEach(x => x.Counts).NotNull().ChildRules(count =>
            count.RuleFor(x => x.Quantity).InclusiveBetween(0, StockQuantities.Maximum));
    }
}

internal sealed class CloseSessionRequestValidator : AbstractValidator<CloseSessionRequest>
{
    public CloseSessionRequestValidator()
    {
        RuleFor(x => x.Lines).NoDuplicateProducts(lines => lines?.Where(l => l is not null).Select(l => l.ProductId));

        RuleForEach(x => x.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(x => x.Sold).InclusiveBetween(0, StockQuantities.Maximum);
            line.RuleFor(x => x.Counted).InclusiveBetween(0, StockQuantities.Maximum);
        });

        // Keeps the per-product waste sum inside an int too.
        RuleFor(x => x.Waste)
            .Must(waste => waste is null || waste.Count <= 1000)
            .WithMessage("'Waste' may hold at most 1000 entries.");

        RuleForEach(x => x.Waste).NotNull().ChildRules(entry =>
        {
            entry.RuleFor(x => x.Quantity).InclusiveBetween(1, StockQuantities.Maximum);
            entry.RuleFor(x => x.Reason).IsInEnum();
            entry.RuleFor(x => x.Note).MaximumLength(StockQuantities.NoteLength);
        });
    }
}

internal static class DateRangeRules
{
    private const int MaximumDays = 366;

    public static void RequireRange<T>(
        this AbstractValidator<T> validator,
        Func<T, DateOnly?> from,
        Func<T, DateOnly?> to)
    {
        validator.RuleFor(x => from(x)).NotNull().OverridePropertyName("From");

        validator.RuleFor(x => to(x))
            .NotNull()
            .Must((query, end) => from(query) is not { } start || end is not { } last
                || (last >= start && last.DayNumber - start.DayNumber < MaximumDays))
            .WithMessage($"'To' must be on or after 'From', and the range at most {MaximumDays} days.")
            .OverridePropertyName("To");
    }
}

internal sealed class SessionListQueryValidator : AbstractValidator<SessionListQuery>
{
    public SessionListQueryValidator() => this.RequireRange(x => x.From, x => x.To);
}

internal sealed class DateRangeQueryValidator : AbstractValidator<DateRangeQuery>
{
    public DateRangeQueryValidator() => this.RequireRange(x => x.From, x => x.To);
}

internal sealed class DifferencesQueryValidator : AbstractValidator<DifferencesQuery>
{
    public DifferencesQueryValidator()
    {
        this.RequireRange(x => x.From, x => x.To);
        RuleFor(x => x.Type).IsInEnum();
    }
}
