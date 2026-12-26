using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;

namespace ChefLan.Logic.Stock.Services;

internal sealed class ProductImportService(
    ISpreadsheetReader reader,
    IProductRepository products,
    IProductCategoryRepository categories,
    IUnitOfWork unitOfWork) : IProductImportService
{
    private const string NewProductUnit = "cái";

    public async Task<Result<ProductImportPreview>> PreviewAsync(
        byte[] file,
        CancellationToken cancellationToken = default)
    {
        var lines = Read(file);

        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var current = await LoadAsync(lines.Value, cancellationToken);
        var next = await products.PeekNextCodeNumberAsync(cancellationToken);

        return await WithGeneratedCodesAsync(current.Preview, current.UsedCodes, () => Task.FromResult(next++));
    }

    public async Task<Result<ProductImportResult>> ApplyAsync(
        byte[] file,
        IReadOnlyCollection<string> trackedGroups,
        CancellationToken cancellationToken = default)
    {
        var lines = Read(file);

        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var tracked = trackedGroups.Select(g => g.Trim()).ToHashSet(KiotVietImport.Names);

        return await unitOfWork.InTransactionAsync<ProductImportResult>(
            async () => await WriteAsync(lines.Value, tracked, cancellationToken),
            cancellationToken);
    }

    private async Task<ProductImportResult> WriteAsync(
        IReadOnlyList<KiotVietImport.Line> lines,
        HashSet<string> tracked,
        CancellationToken cancellationToken)
    {
        var current = await LoadAsync(lines, cancellationToken);
        var preview = await WithGeneratedCodesAsync(
            current.Preview, current.UsedCodes, () => products.NextCodeNumberAsync(cancellationToken));

        var byName = current.Categories.ToDictionary(c => c.Name.Trim(), KiotVietImport.Names);
        var sortOrder = current.Categories.Select(c => c.SortOrder).DefaultIfEmpty(0).Max();
        var categoriesCreated = 0;

        foreach (var group in preview.Groups)
        {
            if (!byName.TryGetValue(group.Name, out var category))
            {
                category = new ProductCategory { Name = group.Name, SortOrder = ++sortOrder };
                categories.Add(category);
                byName.Add(group.Name, category);
                categoriesCreated++;
            }

            category.TrackStockOnImport = tracked.Contains(group.Name);
        }

        // New categories need their ids before products can point at them.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var byId = current.Products.ToDictionary(p => p.Id);
        var trackingOnly = 0;

        foreach (var row in preview.Rows)
        {
            Product product;

            if (row.Action == ProductImportAction.Create)
            {
                product = new Product
                {
                    Code = row.Code!,
                    KiotVietCode = row.KiotVietCode,
                    Unit = NewProductUnit,
                    TrackStock = row.Group is not null && tracked.Contains(row.Group),
                };
                products.Add(product);
            }
            else if (row.Action != ProductImportAction.Error)
            {
                product = byId[row.ProductId!.Value];

                if (row.Group is not null)
                {
                    var track = tracked.Contains(row.Group);

                    if (row.Action == ProductImportAction.Unchanged && product.TrackStock != track)
                    {
                        trackingOnly++;
                    }

                    product.TrackStock = track;
                }

                if (row.Action == ProductImportAction.Unchanged)
                {
                    continue;
                }
            }
            else
            {
                continue;
            }

            var category = row.Group is null ? null : byName[row.Group];

            product.Name = row.Name!;
            product.CategoryId = category?.Id;
            product.Category = category;
            product.SalePriceVnd = row.SalePriceVnd!.Value;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ProductImportResult(
            preview.Counts.Create,
            preview.Counts.Update + trackingOnly,
            preview.Counts.Unchanged - trackingOnly,
            preview.Counts.Error,
            categoriesCreated);
    }

    private Result<IReadOnlyList<KiotVietImport.Line>> Read(byte[] file)
    {
        if (file.Length > ProductImportLimits.MaxFileBytes)
        {
            return StockErrors.ImportTooLarge;
        }

        var sheet = reader.Read(file, ProductImportLimits.MaxRows);

        if (sheet.IsFailure)
        {
            return sheet.Error;
        }

        return sheet.Value.Rows.Count > ProductImportLimits.MaxRows
            ? StockErrors.ImportTooLarge
            : KiotVietImport.Parse(sheet.Value);
    }

    private sealed record Current(
        ProductImportPreview Preview,
        IReadOnlyList<Product> Products,
        IReadOnlyList<ProductCategory> Categories,
        IReadOnlySet<string> UsedCodes);

    private async Task<Current> LoadAsync(
        IReadOnlyList<KiotVietImport.Line> lines,
        CancellationToken cancellationToken)
    {
        var allCategories = (await categories.ListForUpdateAsync(cancellationToken)).ToList();
        var imported = await products.ListWithKiotVietCodeAsync(cancellationToken);
        var usedCodes = (await products.ListCodesAsync(cancellationToken)).ToHashSet();

        return new Current(
            KiotVietImport.Plan(lines, imported, allCategories, usedCodes),
            imported,
            allCategories,
            usedCodes);
    }

    /// <summary>
    /// Numbers the new products whose KiotViet code is taken, the way a manual create does, also stepping over the
    /// codes other new rows of this file are about to use.
    /// </summary>
    private static async Task<ProductImportPreview> WithGeneratedCodesAsync(
        ProductImportPreview preview,
        IReadOnlySet<string> usedCodes,
        Func<Task<long>> nextNumber)
    {
        var reserved = preview.Rows
            .Where(r => r.Action == ProductImportAction.Create)
            .Select(r => r.Code)
            .OfType<string>()
            .Concat(usedCodes)
            .ToHashSet();
        var rows = preview.Rows.ToList();

        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i] is not { Action: ProductImportAction.Create, Code: null })
            {
                continue;
            }

            string code;

            do
            {
                code = ProductCodes.Generated(await nextNumber());
            }
            while (!reserved.Add(code));

            rows[i] = rows[i] with { Code = code };
        }

        return preview with { Rows = rows };
    }
}
