using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Queries;

public static class ProductQueryExtensions
{
    public static IQueryable<Product> WithTrackStock(this IQueryable<Product> products, bool trackStock) =>
        products.Where(p => p.TrackStock == trackStock);

    /// <summary>By category sort order, category name, product name; uncategorised last.</summary>
    public static IOrderedQueryable<Product> InCatalogOrder(this IQueryable<Product> products) =>
        products
            .OrderBy(p => p.CategoryId == null)
            .ThenBy(p => p.Category!.SortOrder)
            .ThenBy(p => p.Category!.Name)
            .ThenBy(p => p.Name)
            .ThenBy(p => p.Id);
}
