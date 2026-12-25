using ChefLan.Commons.Pagination;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IBatchRepository
{
    /// <summary>Newest first.</summary>
    Task<PagedResult<Batch>> ListAsync(
        BatchStatus? status,
        long? enteredByUserId,
        PagedRequest paging,
        CancellationToken cancellationToken = default);

    Task<Batch?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> AnyPendingAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Batch>> ListBySessionAsync(long sessionId, CancellationToken cancellationToken = default);

    /// <summary>Approved batches of sessions in the range (inclusive), with <see cref="Batch.Session"/> loaded.</summary>
    Task<IReadOnlyList<Batch>> ListApprovedAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    void Add(Batch batch);

    void Remove(Batch batch);
}
