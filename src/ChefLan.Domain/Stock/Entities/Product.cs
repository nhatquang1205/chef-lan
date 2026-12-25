using ChefLan.Domain.Common;

namespace ChefLan.Domain.Stock.Entities;

public sealed class Product : AuditableSoftDeletableEntity
{
    /// <summary>Unique among live products; meant to match a KiotViet product code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>KiotViet's "Item code", set only by the import; unique among live products.</summary>
    public string? KiotVietCode { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public long? CategoryId { get; set; }

    public ProductCategory? Category { get; set; }

    public decimal SalePriceVnd { get; set; }

    public int? ShelfLifeDays { get; set; }

    /// <summary>False keeps the product in the catalog but out of the stock workflow.</summary>
    public bool TrackStock { get; set; } = true;

    public string? ImageUrl { get; set; }
}
