namespace ChefLan.Logic.Stock.Contracts;

public sealed record ProductCategoryRequest(string Name, int SortOrder);

public sealed record ProductCategoryResponse(long Id, string Name, int SortOrder, int ProductCount);
