using ChefLan.Domain.Common;
using ChefLan.Domain.Enums;

namespace ChefLan.Domain.Stock.Entities;

/// <summary>Bread thrown away in a session. Replaced as a whole by each save of the close.</summary>
public sealed class WasteEntry : AuditableEntity
{
    public long SessionId { get; set; }

    public long ProductId { get; set; }

    public string ProductCode { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public WasteReason Reason { get; set; }

    public string? Note { get; set; }
}
