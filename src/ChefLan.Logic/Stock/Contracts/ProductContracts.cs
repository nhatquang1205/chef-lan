namespace ChefLan.Logic.Stock.Contracts;

/// <summary>An empty <c>Code</c> generates one on create and keeps the current one on update.</summary>
public sealed record ProductRequest(
    string? Code,
    string Name,
    string Unit,
    long? CategoryId,
    decimal SalePriceVnd,
    int? ShelfLifeDays);

public sealed record ProductCategoryRef(long Id, string Name);

public sealed record ProductResponse(
    long Id,
    string Code,
    string Name,
    string Unit,
    ProductCategoryRef? Category,
    decimal SalePriceVnd,
    int? ShelfLifeDays);
