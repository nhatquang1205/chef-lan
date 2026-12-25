namespace ChefLan.Logic.Stock.Services;

/// <summary>The staff member doing something, with the name to snapshot beside their id.</summary>
public sealed record StockActor(long UserId, string Name, bool IsAdmin);
