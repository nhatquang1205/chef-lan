namespace ChefLan.Logic.Stock.Contracts;

public sealed record KiotVietSalesQuery
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    /// <summary>Shop time on <see cref="From"/>; the start of the day when not set.</summary>
    public TimeOnly? FromTime { get; init; }

    /// <summary>Shop time on <see cref="To"/>, excluded; the end of the day when not set.</summary>
    public TimeOnly? ToTime { get; init; }

    public long? CategoryId { get; init; }

    /// <summary>Only codes that are not in our catalog.</summary>
    public bool? Uncategorized { get; init; }

    public string? Q { get; init; }
}

public sealed record KiotVietSyncResponse(bool Enabled, DateTime? LastSuccessAt, DateTime? LastFailureAt, bool Failing);

public sealed record KiotVietSalesResponse(
    IReadOnlyList<KiotVietSalesItemResponse> Items,
    decimal TotalQuantity,
    KiotVietSyncResponse Sync);

public sealed record KiotVietSalesItemResponse(
    string KiotVietCode,
    string Name,
    decimal Quantity,
    long? ProductId,
    string? CategoryName);

public sealed record KiotVietSessionSalesResponse(
    IReadOnlyList<KiotVietSessionSaleItemResponse> Items,
    KiotVietSyncResponse Sync);

public sealed record KiotVietSessionSaleItemResponse(string KiotVietCode, string Name, decimal Quantity, long? ProductId);

public sealed record KiotVietStatusResponse(KiotVietSyncResponse Sync);
