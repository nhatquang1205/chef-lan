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

    public int Opening { get; set; }

    public int Produced { get; set; }

    public int Sold { get; set; }

    public int Waste { get; set; }

    public int Expected { get; set; }

    /// <summary>The outgoing seller's count; null until the session is closed.</summary>
    public int? Counted { get; set; }

    /// <summary>The incoming seller's own count, only when entered.</summary>
    public int? HandoverCounted { get; set; }

    public int? FinalCounted { get; set; }

    public int? Variance { get; set; }
}
