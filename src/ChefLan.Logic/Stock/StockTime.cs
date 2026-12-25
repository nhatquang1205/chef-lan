using ChefLan.Commons.Time;

namespace ChefLan.Logic.Stock;

/// <summary>
/// The shop's local time. A fixed offset: Vietnam has no DST, and it needs no tz database in the container.
/// </summary>
public static class StockTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    /// <summary>The business date now.</summary>
    public static DateOnly Today(IClock clock) => DateOnly.FromDateTime(clock.UtcNow + Offset);
}
