using ChefLan.DB.Contexts;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Stock;

internal sealed class ShiftRepository(StockDbContext context) : IShiftRepository
{
    public async Task<IReadOnlyList<Shift>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.Shifts
            .AsNoTracking()
            .OrderBy(s => s.StartTime)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);

    public Task<Shift?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        context.Shifts.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public void Add(Shift shift) => context.Shifts.Add(shift);

    /// <summary>Soft delete — the interceptor turns this into an update.</summary>
    public void Remove(Shift shift) => context.Shifts.Remove(shift);
}
