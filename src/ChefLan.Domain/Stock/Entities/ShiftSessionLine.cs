namespace ChefLan.Domain.Stock.Entities;

/// <summary>One product in one session. Stored so that reports never recompute history from the catalog.</summary>
public sealed class ShiftSessionLine
{
    public long Id { get; set; }

    public long SessionId { get; set; }

    public long ProductId { get; set; }

    public string ProductCode { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public decimal Opening { get; set; }

    public decimal Produced { get; set; }

    public decimal Sold { get; set; }

    public decimal Waste { get; set; }

    public decimal Expected { get; set; }

    /// <summary>The outgoing seller's count; null until the session is closed.</summary>
    public decimal? Counted { get; set; }

    /// <summary>The incoming seller's own count, only when entered.</summary>
    public decimal? HandoverCounted { get; set; }

    public decimal? FinalCounted { get; set; }

    public decimal? Variance { get; set; }
}
