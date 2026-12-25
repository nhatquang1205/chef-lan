using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IProductCategoryRepository
{
    /// <summary>By sort order, then name.</summary>
    Task<IReadOnlyList<ProductCategory>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>All live categories, tracked so the import can change them.</summary>
    Task<IReadOnlyList<ProductCategory>> ListForUpdateAsync(CancellationToken cancellationToken = default);

    Task<ProductCategory?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string name, long? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Live products per category id; a category with none is absent.</summary>
    Task<IReadOnlyDictionary<long, int>> CountProductsAsync(CancellationToken cancellationToken = default);

    void Add(ProductCategory category);

    void Remove(ProductCategory category);
}
