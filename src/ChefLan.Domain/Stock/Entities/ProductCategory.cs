using ChefLan.Domain.Common;

namespace ChefLan.Domain.Stock.Entities;

public sealed class ProductCategory : AuditableSoftDeletableEntity
{
    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }
}
