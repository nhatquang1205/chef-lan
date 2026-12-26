namespace ChefLan.Logic.Stock.Contracts;

public static class ProductImportLimits
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxRows = 5000;
}

public enum ProductImportAction
{
    Create,
    Update,
    Unchanged,
    Error,
}

public sealed record ProductImportCounts(int Create, int Update, int Unchanged, int Error);

/// <summary>A null <c>CategoryId</c> means the category will be created.</summary>
public sealed record ProductImportGroup(string Name, int RowCount, long? CategoryId, bool TrackStock);

/// <summary>
/// <c>Code</c> is our product code: the one a new product will get, or the matched product's. An <c>Error</c> row has no
/// code, and a null KiotViet code, name or price where the file's value is missing or unusable.
/// <c>TrackStock</c> is the matched product's current tracking, null when there is none.
/// </summary>
public sealed record ProductImportRow(
    int RowNumber,
    string? KiotVietCode,
    string? Name,
    string? Group,
    decimal? SalePriceVnd,
    ProductImportAction Action,
    long? ProductId,
    string? Code,
    IReadOnlyList<string> Changes,
    string? Error,
    bool? TrackStock);

public sealed record ProductImportMissing(long ProductId, string Code, string Name, string KiotVietCode);

public sealed record ProductImportPreview(
    ProductImportCounts Counts,
    IReadOnlyList<ProductImportGroup> Groups,
    IReadOnlyList<ProductImportRow> Rows,
    IReadOnlyList<ProductImportMissing> NotInFile);

public sealed record ProductImportResult(int Created, int Updated, int Unchanged, int Errors, int CategoriesCreated);
