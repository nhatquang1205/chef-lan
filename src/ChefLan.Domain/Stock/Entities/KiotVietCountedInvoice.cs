namespace ChefLan.Domain.Stock.Entities;

/// <summary>A counted KiotViet invoice; what it sold is in <see cref="KiotVietInvoiceLine"/>. Kept forever.</summary>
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

    /// <summary>False only for invoices counted before lines were stored, until the sync has read them again.</summary>
    public bool LinesStored { get; set; }
}
