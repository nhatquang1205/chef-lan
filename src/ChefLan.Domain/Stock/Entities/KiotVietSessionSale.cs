namespace ChefLan.Domain.Stock.Entities;

/// <summary>What KiotViet sold of one item code during one shift session.</summary>
public sealed class KiotVietSessionSale
{
    public long SessionId { get; set; }

    public string KiotVietCode { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}
