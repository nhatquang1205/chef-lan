using ChefLan.Domain.Common;

namespace ChefLan.Domain.Stock.Entities;

public sealed class ProductCategory : AuditableSoftDeletableEntity
{
    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    /// <summary>The "Quản lý tồn" tick remembered from the last KiotViet import.</summary>
    public bool TrackStockOnImport { get; set; }
}
