namespace ChefLan.Domain.Stock.Entities;

/// <summary>A KiotViet invoice already added to the totals: ids and times only, never its content.</summary>
public sealed class KiotVietCountedInvoice
{
    /// <summary>KiotViet's invoice id.</summary>
    public long InvoiceId { get; set; }

    public DateTime PurchasedAt { get; set; }

    public DateOnly BusinessDate { get; set; }

    /// <summary>The shift session it was counted in; null when none was running at the time of sale.</summary>
    public long? SessionId { get; set; }

    public DateTime CountedAt { get; set; }

    public DateTime? CancelledAt { get; set; }
}
