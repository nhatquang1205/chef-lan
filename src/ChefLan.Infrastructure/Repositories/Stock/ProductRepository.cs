using ChefLan.DB;
using ChefLan.DB.Contexts;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Queries;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Stock;

internal sealed class ProductRepository(StockDbContext context) : IProductRepository
{
    public async Task<IReadOnlyList<Product>> ListAsync(
        string? search,
        long? categoryId,
        bool? trackStock,
        CancellationToken cancellationToken = default)
    {
        var query = context.Products.AsNoTracking().Include(p => p.Category).AsQueryable();

        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (trackStock is not null)
        {
            query = query.WithTrackStock(trackStock.Value);
        }

        if (search is not null)
        {
            var pattern = LikePattern.Contains(search);
            query = query.Where(p =>
                EF.Functions.ILike(p.Name, pattern, LikePattern.EscapeCharacter) ||
                EF.Functions.ILike(p.Code, pattern, LikePattern.EscapeCharacter));
        }

        return await query.InCatalogOrder().ToListAsync(cancellationToken);
    }

    public Task<Product?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        context.Products.Include(p => p.Category).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Product>> GetByIdsIncludingDeletedAsync(
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken = default) =>
        await context.Products
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToListAsync(cancellationToken);

    public Task<bool> CodeExistsAsync(string code, long? exceptId, CancellationToken cancellationToken = default) =>
        context.Products.AnyAsync(p => p.Code == code && p.Id != exceptId, cancellationToken);

    public async Task<long> NextCodeNumberAsync(CancellationToken cancellationToken = default) =>
        (await context.Database
            .SqlQueryRaw<long>(
                $"SELECT nextval('{ChefLanSchemas.Stock}.{StockDbContext.ProductCodeSequence}') AS \"Value\"")
            .ToListAsync(cancellationToken))
            .Single();

    public async Task<long> PeekNextCodeNumberAsync(CancellationToken cancellationToken = default) =>
        (await context.Database
            .SqlQueryRaw<long>(
                $"SELECT CASE WHEN is_called THEN last_value + 1 ELSE last_value END AS \"Value\" FROM {ChefLanSchemas.Stock}.{StockDbContext.ProductCodeSequence}")
            .ToListAsync(cancellationToken))
            .Single();

    public async Task<IReadOnlyList<string>> ListCodesAsync(CancellationToken cancellationToken = default) =>
        await context.Products.Select(p => p.Code).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Product>> ListWithKiotVietCodeAsync(CancellationToken cancellationToken = default) =>
        await context.Products
            .Where(p => p.KiotVietCode != null)
            .OrderBy(p => p.Code)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> GetUnitsAsync(CancellationToken cancellationToken = default) =>
        await context.Products
            .Select(p => p.Unit)
            .Distinct()
            .OrderBy(u => u)
            .ToListAsync(cancellationToken);

    public void Add(Product product) => context.Products.Add(product);

    /// <summary>Soft delete — the interceptor turns this into an update.</summary>
    public void Remove(Product product) => context.Products.Remove(product);
}
