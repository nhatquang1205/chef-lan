using ChefLan.Commons.Money;
using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Mapping;

namespace ChefLan.Logic.Stock.Services;

internal sealed class ProductService(
    IProductRepository products,
    IProductCategoryRepository categories,
    IUnitOfWork unitOfWork) : IProductService
{
    public async Task<IReadOnlyList<ProductResponse>> ListAsync(
        string? search,
        long? categoryId,
        bool? trackStock,
        CancellationToken cancellationToken = default) =>
        (await products.ListAsync(
            string.IsNullOrWhiteSpace(search) ? null : search.Trim(), categoryId, trackStock, cancellationToken))
            .Select(p => p.ToResponse())
            .ToList();

    public Task<IReadOnlyList<string>> ListUnitsAsync(CancellationToken cancellationToken = default) =>
        products.GetUnitsAsync(cancellationToken);

    public async Task<Result<ProductResponse>> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(id, cancellationToken);

        return product is null ? StockErrors.ProductNotFound(id) : product.ToResponse();
    }

    public async Task<Result<ProductResponse>> CreateAsync(
        ProductRequest request,
        CancellationToken cancellationToken = default)
    {
        var product = new Product();
        var code = ProductCodes.Normalize(request.Code);
        var applied = await ApplyAsync(product, request, code, cancellationToken);

        if (applied.IsFailure)
        {
            return applied.Error;
        }

        // Only after every check, so a refused request does not use up a number.
        product.Code = code ?? await GenerateCodeAsync(cancellationToken);

        products.Add(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return product.ToResponse();
    }

    public async Task<Result<ProductResponse>> UpdateAsync(
        long id,
        ProductRequest request,
        CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(id, cancellationToken);

        if (product is null)
        {
            return StockErrors.ProductNotFound(id);
        }

        var code = ProductCodes.Normalize(request.Code);
        var applied = await ApplyAsync(product, request, code, cancellationToken);

        if (applied.IsFailure)
        {
            return applied.Error;
        }

        product.Code = code ?? product.Code;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return product.ToResponse();
    }

    public async Task<Result> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(StockErrors.ProductNotFound(id));
        }

        products.Remove(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>Checks the request and copies everything but the code. Nothing is touched when it fails.</summary>
    private async Task<Result> ApplyAsync(
        Product product,
        ProductRequest request,
        string? code,
        CancellationToken cancellationToken)
    {
        ProductCategory? category = null;

        if (request.CategoryId is { } categoryId)
        {
            category = await categories.GetByIdAsync(categoryId, cancellationToken);

            if (category is null)
            {
                return Result.Failure(StockErrors.UnknownCategory(categoryId));
            }
        }

        if (code is not null
            && await products.CodeExistsAsync(code, product.Id == 0 ? null : product.Id, cancellationToken))
        {
            return Result.Failure(StockErrors.ProductCodeTaken);
        }

        product.Name = request.Name.Trim();
        product.Unit = request.Unit.Trim();
        product.CategoryId = category?.Id;
        product.Category = category;
        product.SalePriceVnd = Vnd.Normalize(request.SalePriceVnd);
        product.ShelfLifeDays = request.ShelfLifeDays;
        product.TrackStock = request.TrackStock ?? product.TrackStock;
        product.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();

        return Result.Success();
    }

    private async Task<string> GenerateCodeAsync(CancellationToken cancellationToken)
    {
        string code;

        do
        {
            code = ProductCodes.Generated(await products.NextCodeNumberAsync(cancellationToken));
        }
        while (await products.CodeExistsAsync(code, null, cancellationToken));

        return code;
    }
}
