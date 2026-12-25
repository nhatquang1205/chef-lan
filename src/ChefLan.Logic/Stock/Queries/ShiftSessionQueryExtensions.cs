using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Queries;

public static class ShiftSessionQueryExtensions
{
    /// <summary>The session that was running at <paramref name="at"/>: opened by then and not yet closed, whatever its status now.</summary>
    public static IQueryable<ShiftSession> RunningAt(this IQueryable<ShiftSession> sessions, DateTime at) =>
        sessions
            .Where(s => s.OpenedAt <= at && (s.ClosedAt == null || at < s.ClosedAt))
            .OrderByDescending(s => s.OpenedAt);
}
