using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Interfaces;

/// <summary>Quantity of one normalized KiotViet item code.</summary>
public sealed record KiotVietSoldLine(string KiotVietCode, string ProductName, decimal Quantity);

public interface IKiotVietSalesRepository
{
    Task<IReadOnlyList<KiotVietCountedInvoice>> ListCountedAsync(
        IReadOnlyCollection<long> invoiceIds,
        CancellationToken cancellationToken = default);

    /// <summary>Written immediately. False when the invoice id is already there.</summary>
    Task<bool> TryAddCountedAsync(KiotVietCountedInvoice invoice, CancellationToken cancellationToken = default);

    /// <summary>Written immediately. False when it was already marked, or is not counted.</summary>
    Task<bool> TryMarkCancelledAsync(long invoiceId, DateTime cancelledAt, CancellationToken cancellationToken = default);

    /// <summary>The shift session running at that moment, if any.</summary>
    Task<long?> FindSessionIdAsync(DateTime at, CancellationToken cancellationToken = default);

    /// <summary>Adds to the day's totals and, with a session, to the session's. Written immediately.</summary>
    Task AddSalesAsync(
        DateOnly businessDate,
        long? sessionId,
        IReadOnlyList<KiotVietSoldLine> lines,
        DateTime now,
        CancellationToken cancellationToken = default);

    /// <summary>The reverse of <see cref="AddSalesAsync"/>, never below 0.</summary>
    Task SubtractSalesAsync(
        DateOnly businessDate,
        long? sessionId,
        IReadOnlyList<KiotVietSoldLine> lines,
        DateTime now,
        CancellationToken cancellationToken = default);

    Task<int> DeleteCountedBeforeAsync(DateTime purchasedBefore, CancellationToken cancellationToken = default);

    /// <summary>Tracked for writing; null before the first poll.</summary>
    Task<KiotVietSyncState?> GetStateAsync(CancellationToken cancellationToken = default);

    void AddState(KiotVietSyncState state);

    /// <summary>Both dates are inclusive.</summary>
    Task<IReadOnlyList<KiotVietDailySale>> ListDailyAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<KiotVietSessionSale>> ListSessionAsync(long sessionId, CancellationToken cancellationToken = default);
}
