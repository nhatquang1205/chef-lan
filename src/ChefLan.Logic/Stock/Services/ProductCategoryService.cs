using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Mapping;

namespace ChefLan.Logic.Stock.Services;

internal sealed class ProductCategoryService(
    IProductCategoryRepository categories,
    IUnitOfWork unitOfWork) : IProductCategoryService
{
    public async Task<IReadOnlyList<ProductCategoryResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var all = await categories.ListAsync(cancellationToken);
        var counts = await categories.CountProductsAsync(cancellationToken);

        return all.Select(c => c.ToResponse(counts.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<Result<ProductCategoryResponse>> CreateAsync(
        ProductCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();

        if (await categories.NameExistsAsync(name, null, cancellationToken))
        {
            return StockErrors.CategoryNameTaken;
        }

        var category = new ProductCategory { Name = name, SortOrder = request.SortOrder };

        categories.Add(category);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return category.ToResponse(0);
    }

    public async Task<Result<ProductCategoryResponse>> UpdateAsync(
        long id,
        ProductCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var category = await categories.GetByIdAsync(id, cancellationToken);

        if (category is null)
        {
            return StockErrors.CategoryNotFound(id);
        }

        var name = request.Name.Trim();

        if (await categories.NameExistsAsync(name, id, cancellationToken))
        {
            return StockErrors.CategoryNameTaken;
        }

        category.Name = name;
        category.SortOrder = request.SortOrder;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var counts = await categories.CountProductsAsync(cancellationToken);

        return category.ToResponse(counts.GetValueOrDefault(id));
    }

    public async Task<Result> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var category = await categories.GetByIdAsync(id, cancellationToken);

        if (category is null)
        {
            return Result.Failure(StockErrors.CategoryNotFound(id));
        }

        var counts = await categories.CountProductsAsync(cancellationToken);

        if (counts.GetValueOrDefault(id) > 0)
        {
            return Result.Failure(StockErrors.CategoryInUse);
        }

        categories.Remove(category);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
