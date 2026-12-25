using ChefLan.DB.Contexts;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Stock;

internal sealed class ProductCategoryRepository(StockDbContext context) : IProductCategoryRepository
{
    public async Task<IReadOnlyList<ProductCategory>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.ProductCategories
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProductCategory>> ListForUpdateAsync(CancellationToken cancellationToken = default) =>
        await context.ProductCategories.ToListAsync(cancellationToken);

    public Task<ProductCategory?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        context.ProductCategories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> NameExistsAsync(string name, long? exceptId, CancellationToken cancellationToken = default) =>
        context.ProductCategories.AnyAsync(c => c.Name.ToLower() == name.ToLower() && c.Id != exceptId, cancellationToken);

    public async Task<IReadOnlyDictionary<long, int>> CountProductsAsync(CancellationToken cancellationToken = default) =>
        await context.Products
            .Where(p => p.CategoryId != null)
            .GroupBy(p => p.CategoryId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public void Add(ProductCategory category) => context.ProductCategories.Add(category);

    /// <summary>Soft delete — the interceptor turns this into an update.</summary>
    public void Remove(ProductCategory category) => context.ProductCategories.Remove(category);
}
