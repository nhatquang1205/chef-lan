namespace ChefLan.Domain.Stock.Entities;

/// <summary>The single row (id 1) recording how the KiotViet sync is doing.</summary>
public sealed class KiotVietSyncState
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public DateTime? LastSuccessAt { get; set; }

    public DateTime? LastFailureAt { get; set; }

    /// <summary>A short reason; never a token or a response body.</summary>
    public string? LastError { get; set; }

    /// <summary>When the current run of failures began; null while the sync works.</summary>
    public DateTime? FailingSince { get; set; }
}
