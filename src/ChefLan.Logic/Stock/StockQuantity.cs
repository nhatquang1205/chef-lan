namespace ChefLan.Logic.Stock;

/// <summary>Stock quantities are numeric(12,3): the shop sells halves.</summary>
internal static class StockQuantity
{
    public const int Decimals = 3;

    /// <summary>
    /// Drops trailing zeros, so a response carries 5 and 2.5, not the 5.000 and 2.500 that Postgres reads back.
    /// </summary>
    public static decimal Normalize(decimal value) => value / 1.0000000000000000000000000000m;

    public static decimal? Normalize(decimal? value) => value is { } number ? Normalize(number) : null;
}
