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

    /// <summary>Written immediately. A code the invoice already has is left as it is.</summary>
    Task AddLinesAsync(
        long invoiceId,
        IReadOnlyList<KiotVietSoldLine> lines,
        CancellationToken cancellationToken = default);

    /// <summary>Counted invoices whose lines were never stored, oldest sale first.</summary>
    Task<IReadOnlyList<KiotVietCountedInvoice>> ListWithoutLinesAsync(
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Written immediately.</summary>
    Task MarkLinesStoredAsync(long invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Tracked for writing; null before the first poll.</summary>
    Task<KiotVietSyncState?> GetStateAsync(CancellationToken cancellationToken = default);

    void AddState(KiotVietSyncState state);

    /// <summary>
    /// Sold per code by invoices not cancelled and purchased in [<paramref name="from"/>, <paramref name="to"/>), with
    /// the name on the latest of them.
    /// </summary>
    Task<IReadOnlyList<KiotVietSoldLine>> SumSoldAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default);

    /// <summary>As <see cref="SumSoldAsync"/>, for the invoices counted in that shift session.</summary>
    Task<IReadOnlyList<KiotVietSoldLine>> SumSoldInSessionAsync(
        long sessionId,
        CancellationToken cancellationToken = default);
}
