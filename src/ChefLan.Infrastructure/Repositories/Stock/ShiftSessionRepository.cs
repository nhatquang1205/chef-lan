using ChefLan.Commons.Pagination;
using ChefLan.DB.Contexts;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Stock;

internal sealed class ShiftSessionRepository(StockDbContext context) : IShiftSessionRepository
{
    public Task<ShiftSession?> GetUnlockedAsync(CancellationToken cancellationToken = default) =>
        WithDetails().FirstOrDefaultAsync(s => s.Status != ShiftSessionStatus.Locked, cancellationToken);

    public Task<ShiftSession?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        WithDetails().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(DateOnly businessDate, long shiftId, CancellationToken cancellationToken = default) =>
        context.ShiftSessions.AnyAsync(s => s.BusinessDate == businessDate && s.ShiftId == shiftId, cancellationToken);

    public async Task<PagedResult<ShiftSession>> ListAsync(
        DateOnly from,
        DateOnly to,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var query = context.ShiftSessions.AsNoTracking().Where(s => s.BusinessDate >= from && s.BusinessDate <= to);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Include(s => s.Lines)
            .OrderByDescending(s => s.BusinessDate)
            .ThenByDescending(s => s.ShiftStartTime)
            .ThenByDescending(s => s.Id)
            .Skip(paging.Skip)
            .Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<ShiftSession>.Create(items, paging.Page, paging.PageSize, total);
    }

    public async Task<IReadOnlyList<ShiftSession>> ListLockedAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await context.ShiftSessions
            .AsNoTracking()
            .Include(s => s.Lines)
            .Where(s => s.Status == ShiftSessionStatus.Locked && s.BusinessDate >= from && s.BusinessDate <= to)
            .ToListAsync(cancellationToken);

    public void Add(ShiftSession session) => context.ShiftSessions.Add(session);

    public void RemoveLine(ShiftSession session, ShiftSessionLine line)
    {
        context.ShiftSessionLines.Remove(line);
        session.Lines.Remove(line);
    }

    public void RemoveWaste(ShiftSession session, WasteEntry entry)
    {
        context.WasteEntries.Remove(entry);
        session.Waste.Remove(entry);
    }

    private IQueryable<ShiftSession> WithDetails() =>
        context.ShiftSessions.Include(s => s.Lines).Include(s => s.Waste).AsSplitQuery();
}
