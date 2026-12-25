using ChefLan.Commons.Results;
using ChefLan.Logic.Stock.Contracts;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IProductCategoryService
{
    Task<IReadOnlyList<ProductCategoryResponse>> ListAsync(CancellationToken cancellationToken = default);

    Task<Result<ProductCategoryResponse>> CreateAsync(ProductCategoryRequest request, CancellationToken cancellationToken = default);

    Task<Result<ProductCategoryResponse>> UpdateAsync(long id, ProductCategoryRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(long id, CancellationToken cancellationToken = default);
}

public interface IProductService
{
    Task<IReadOnlyList<ProductResponse>> ListAsync(
        string? search,
        long? categoryId,
        bool? trackStock,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> ListUnitsAsync(CancellationToken cancellationToken = default);

    Task<Result<ProductResponse>> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<Result<ProductResponse>> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default);

    Task<Result<ProductResponse>> UpdateAsync(long id, ProductRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(long id, CancellationToken cancellationToken = default);
}

public interface IShiftService
{
    Task<IReadOnlyList<ShiftResponse>> ListAsync(CancellationToken cancellationToken = default);

    Task<Result<ShiftResponse>> CreateAsync(ShiftRequest request, CancellationToken cancellationToken = default);

    Task<Result<ShiftResponse>> UpdateAsync(long id, ShiftRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(long id, CancellationToken cancellationToken = default);
}
