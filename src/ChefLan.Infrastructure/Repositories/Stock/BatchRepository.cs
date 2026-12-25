using ChefLan.Commons.Pagination;
using ChefLan.DB.Contexts;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Stock;

internal sealed class BatchRepository(StockDbContext context) : IBatchRepository
{
    public async Task<PagedResult<Batch>> ListAsync(
        BatchStatus? status,
        long? enteredByUserId,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var query = context.Batches.AsNoTracking();

        if (status is not null)
        {
            query = query.Where(b => b.Status == status);
        }

        if (enteredByUserId is not null)
        {
            query = query.Where(b => b.EnteredByUserId == enteredByUserId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => b.Id)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<Batch>.Create(items, paging.Page, paging.PageSize, total);
    }

    public Task<Batch?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        context.Batches.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<bool> AnyPendingAsync(CancellationToken cancellationToken = default) =>
        context.Batches.AnyAsync(b => b.Status == BatchStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<Batch>> ListBySessionAsync(
        long sessionId,
        CancellationToken cancellationToken = default) =>
        await context.Batches
            .AsNoTracking()
            .Where(b => b.SessionId == sessionId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Batch>> ListApprovedAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await context.Batches
            .AsNoTracking()
            .Include(b => b.Session)
            .Where(b => b.Status == BatchStatus.Approved
                && b.Session!.BusinessDate >= from
                && b.Session.BusinessDate <= to)
            .ToListAsync(cancellationToken);

    public void Add(Batch batch) => context.Batches.Add(batch);

    public void Remove(Batch batch) => context.Batches.Remove(batch);
}
