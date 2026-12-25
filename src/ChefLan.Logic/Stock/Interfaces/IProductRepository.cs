using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IProductRepository
{
    /// <summary>In catalog order, with the category loaded. <paramref name="search"/> matches name or code; null filters are ignored.</summary>
    Task<IReadOnlyList<Product>> ListAsync(
        string? search,
        long? categoryId,
        bool? trackStock,
        CancellationToken cancellationToken = default);

    /// <summary>With the category loaded.</summary>
    Task<Product?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>For history rows: a soft-deleted product is returned too, with IsDeleted set.</summary>
    Task<IReadOnlyList<Product>> GetByIdsIncludingDeletedAsync(
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken = default);

    Task<bool> CodeExistsAsync(string code, long? exceptId, CancellationToken cancellationToken = default);

    Task<long> NextCodeNumberAsync(CancellationToken cancellationToken = default);

    /// <summary>The number NextCodeNumberAsync would return, without using it up.</summary>
    Task<long> PeekNextCodeNumberAsync(CancellationToken cancellationToken = default);

    /// <summary>The codes of all live products.</summary>
    Task<IReadOnlyList<string>> ListCodesAsync(CancellationToken cancellationToken = default);

    /// <summary>Live products that have a KiotViet code, tracked so the import can change them.</summary>
    Task<IReadOnlyList<Product>> ListWithKiotVietCodeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetUnitsAsync(CancellationToken cancellationToken = default);

    void Add(Product product);

    void Remove(Product product);
}
