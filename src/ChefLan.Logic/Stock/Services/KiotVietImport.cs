using System.Globalization;
using ChefLan.Commons.Money;
using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;

namespace ChefLan.Logic.Stock.Services;

/// <summary>What importing a KiotViet product export would do. Pure: reads nothing, changes nothing.</summary>
internal static class KiotVietImport
{
    private const string CodeColumn = "Item code";
    private const string NameColumn = "Dish name";
    private const string GroupColumn = "Dish Group (3 Levels)";
    private const string PriceColumn = "Selling price";

    private const int MaxTextLength = 200;
    private const decimal PriceLimit = 1_000_000_000_000m;

    public static StringComparer Names => StringComparer.OrdinalIgnoreCase;

    /// <summary>A row of the file, trimmed; <c>Error</c> is the first thing wrong with it.</summary>
    public sealed record Line(int RowNumber, string? Code, string? Name, string? Group, decimal? Price, string? Error);

    public static Result<IReadOnlyList<Line>> Parse(Spreadsheet sheet)
    {
        string[] columns = [CodeColumn, NameColumn, GroupColumn, PriceColumn];
        var header = sheet.Header.Select(h => h.Trim()).ToList();
        var indexes = columns.Select(c => header.FindIndex(h => Names.Equals(h, c))).ToArray();
        var missing = columns.Where((_, i) => indexes[i] < 0).ToList();

        if (missing.Count > 0)
        {
            return StockErrors.ImportMissingColumns(missing);
        }

        var cells = sheet.Rows
            .Select(row => (row.Number, Values: indexes
                .Select(i => i < row.Cells.Count ? row.Cells[i].Trim() : string.Empty)
                .ToArray()))
            .ToList();

        var duplicates = cells
            .Select(c => ProductCodes.Normalize(c.Values[0]))
            .OfType<string>()
            .GroupBy(code => code)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        return cells.Select(c => ToLine(c.Number, c.Values, duplicates)).ToList();
    }

    private static Line ToLine(int rowNumber, string[] values, HashSet<string> duplicates)
    {
        var code = ProductCodes.Normalize(values[0]);
        var name = values[1].Length == 0 ? null : values[1];
        var group = values[2].Length == 0 ? null : values[2];
        decimal? price = decimal.TryParse(values[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            && Vnd.IsValid(parsed)
            && parsed < PriceLimit
                ? Vnd.Normalize(parsed)
                : null;

        var error = code is null ? "missing_code"
            : !ProductCodes.IsValid(code) ? "invalid_code"
            : duplicates.Contains(code) ? "duplicate_code"
            : name is null ? "missing_name"
            : name.Length > MaxTextLength ? "name_too_long"
            : group?.Length > MaxTextLength ? "group_too_long"
            : price is null ? "invalid_price"
            : null;

        return new Line(rowNumber, code, name, group, price, error);
    }

    /// <param name="products">The live products that have a KiotViet code.</param>
    /// <param name="usedCodes">The codes of all live products.</param>
    /// <returns>A <c>Create</c> row whose <c>Code</c> is null needs a generated one.</returns>
    public static ProductImportPreview Plan(
        IReadOnlyList<Line> lines,
        IReadOnlyList<Product> products,
        IReadOnlyList<ProductCategory> categories,
        IReadOnlySet<string> usedCodes)
    {
        var byKiotVietCode = products.ToDictionary(p => p.KiotVietCode!);
        var byName = categories.ToDictionary(c => c.Name.Trim(), Names);
        var rows = lines.Select(line => ToRow(line, byKiotVietCode, byName, usedCodes)).ToList();

        var groups = rows
            .Where(r => r.Action != ProductImportAction.Error && r.Group is not null)
            .GroupBy(r => r.Group!, Names)
            .Select(g =>
            {
                var category = byName.GetValueOrDefault(g.Key);

                return new ProductImportGroup(g.Key, g.Count(), category?.Id, category?.TrackStockOnImport ?? false);
            })
            .ToList();

        var inFile = lines.Select(l => l.Code).OfType<string>().ToHashSet();
        var notInFile = products
            .Where(p => !inFile.Contains(p.KiotVietCode!))
            .Select(p => new ProductImportMissing(p.Id, p.Code, p.Name, p.KiotVietCode!))
            .ToList();

        int Count(ProductImportAction action) => rows.Count(r => r.Action == action);

        return new ProductImportPreview(
            new ProductImportCounts(
                Count(ProductImportAction.Create),
                Count(ProductImportAction.Update),
                Count(ProductImportAction.Unchanged),
                Count(ProductImportAction.Error)),
            groups,
            rows,
            notInFile);
    }

    private static ProductImportRow ToRow(
        Line line,
        Dictionary<string, Product> products,
        Dictionary<string, ProductCategory> categories,
        IReadOnlySet<string> usedCodes)
    {
        var row = new ProductImportRow(
            line.RowNumber, line.Code, line.Name, line.Group, line.Price,
            ProductImportAction.Error, null, null, [], line.Error, null);

        if (line.Error is not null)
        {
            return row;
        }

        if (!products.TryGetValue(line.Code!, out var product))
        {
            return row with
            {
                Action = ProductImportAction.Create,
                Code = usedCodes.Contains(line.Code!) ? null : line.Code,
            };
        }

        var category = line.Group is null ? null : categories.GetValueOrDefault(line.Group);
        var categoryChanged = line.Group is null
            ? product.CategoryId is not null
            : category is null || product.CategoryId != category.Id;
        var changes = new List<string>();

        if (product.Name != line.Name)
        {
            changes.Add("name");
        }

        if (categoryChanged)
        {
            changes.Add("category");
        }

        if (product.SalePriceVnd != line.Price)
        {
            changes.Add("salePrice");
        }

        return row with
        {
            Action = changes.Count > 0 ? ProductImportAction.Update : ProductImportAction.Unchanged,
            ProductId = product.Id,
            Code = product.Code,
            Changes = changes,
            TrackStock = product.TrackStock,
        };
    }
}
