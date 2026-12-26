namespace ChefLan.Domain.Stock.Entities;

/// <summary>What KiotViet sold of one item code on one business date.</summary>
public sealed class KiotVietDailySale
{
    public DateOnly BusinessDate { get; set; }

    public string KiotVietCode { get; set; } = string.Empty;

    /// <summary>The latest name KiotViet used for the code.</summary>
    public string ProductName { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    public DateTime UpdatedAt { get; set; }
}
