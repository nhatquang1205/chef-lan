using ChefLan.Commons.Pagination;
using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IShiftSessionRepository
{
    /// <summary>The one session that is not locked, with lines and waste, tracked for writing.</summary>
    Task<ShiftSession?> GetUnlockedAsync(CancellationToken cancellationToken = default);

    /// <summary>With lines and waste, tracked for writing.</summary>
    Task<ShiftSession?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(DateOnly businessDate, long shiftId, CancellationToken cancellationToken = default);

    /// <summary>Newest first, with lines. Both dates are inclusive.</summary>
    Task<PagedResult<ShiftSession>> ListAsync(
        DateOnly from,
        DateOnly to,
        PagedRequest paging,
        CancellationToken cancellationToken = default);

    /// <summary>Locked sessions with their lines. Both dates are inclusive.</summary>
    Task<IReadOnlyList<ShiftSession>> ListLockedAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    void Add(ShiftSession session);

    void RemoveLine(ShiftSession session, ShiftSessionLine line);

    void RemoveWaste(ShiftSession session, WasteEntry entry);
}
