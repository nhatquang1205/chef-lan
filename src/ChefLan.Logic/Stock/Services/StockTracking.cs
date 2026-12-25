using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Services;

internal static class StockTracking
{
    /// <summary>
    /// A new stock entry needs a tracked product. One that is already part of the session stays usable after being
    /// switched off, or stock on hand could not be counted.
    /// </summary>
    public static bool Accepts(Product product, bool alreadyThere) => product.TrackStock || alreadyThere;
}
