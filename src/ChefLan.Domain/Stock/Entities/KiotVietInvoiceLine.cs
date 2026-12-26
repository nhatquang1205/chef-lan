namespace ChefLan.Domain.Stock.Entities;

/// <summary>What one KiotViet invoice sold of one item code. Never a price or a customer.</summary>
public sealed class KiotVietInvoiceLine
{
    public long Id { get; set; }

    public long InvoiceId { get; set; }

    public string KiotVietCode { get; set; } = string.Empty;

    /// <summary>The name KiotViet used on that invoice.</summary>
    public string ProductName { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}
