using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;

namespace ChefLan.Logic.Stock.Services;

/// <summary>Every number comes from stored columns; nothing is recomputed from the catalog.</summary>
internal sealed class StockReportService(IShiftSessionRepository sessions, IBatchRepository batches)
    : IStockReportService
{
    public async Task<SummaryReportResponse> GetSummaryAsync(
        DateRangeQuery query,
        CancellationToken cancellationToken = default)
    {
        // The validator has already required both dates.
        var (from, to) = (query.From!.Value, query.To!.Value);
        var locked = await sessions.ListLockedAsync(from, to, cancellationToken);

        var items = locked
            .OrderBy(s => s.BusinessDate)
            .ThenBy(s => s.ShiftStartTime)
            .SelectMany(s => s.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g =>
            {
                var latest = g.Last();

                return new SummaryItemResponse(
                    g.Key,
                    latest.ProductCode,
                    latest.ProductName,
                    latest.Unit,
                    StockQuantity.Normalize(g.Sum(l => l.Produced)),
                    StockQuantity.Normalize(g.Sum(l => l.Sold)),
                    StockQuantity.Normalize(g.Sum(l => l.Waste)),
                    StockQuantity.Normalize(g.Sum(l => l.Variance ?? 0)));
            })
            .OrderBy(i => i.ProductCode, StringComparer.Ordinal)
            .ThenBy(i => i.ProductId)
            .ToList();

        return new SummaryReportResponse(from, to, locked.Count, items);
    }

    public async Task<IReadOnlyList<DifferenceResponse>> GetDifferencesAsync(
        DifferencesQuery query,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = (query.From!.Value, query.To!.Value);
        var rows = new List<(TimeOnly Start, DifferenceResponse Row)>();

        if (query.Type is null or DifferenceType.Count or DifferenceType.Handover)
        {
            foreach (var session in await sessions.ListLockedAsync(from, to, cancellationToken))
            {
                foreach (var line in session.Lines)
                {
                    if (query.Type is null or DifferenceType.Count && line.Variance is not null and not 0)
                    {
                        rows.Add((session.ShiftStartTime, LineDifference(
                            DifferenceType.Count, session, line, line.Expected, line.FinalCounted!.Value, null)));
                    }

                    if (query.Type is null or DifferenceType.Handover
                        && line is { HandoverCounted: { } incoming, Counted: { } outgoing }
                        && incoming != outgoing)
                    {
                        rows.Add((session.ShiftStartTime, LineDifference(
                            DifferenceType.Handover, session, line, outgoing, incoming, session.LockedByName)));
                    }
                }
            }
        }

        if (query.Type is null or DifferenceType.Batch)
        {
            foreach (var batch in await batches.ListApprovedAsync(from, to, cancellationToken))
            {
                if (batch.ApprovedQuantity is not { } approved || approved == batch.Quantity)
                {
                    continue;
                }

                var session = batch.Session!;
                rows.Add((session.ShiftStartTime, new DifferenceResponse(
                    DifferenceType.Batch,
                    session.BusinessDate,
                    session.Id,
                    session.ShiftName,
                    batch.ProductId,
                    batch.ProductCode,
                    batch.ProductName,
                    batch.Unit,
                    StockQuantity.Normalize(batch.Quantity),
                    StockQuantity.Normalize(approved),
                    StockQuantity.Normalize(approved - batch.Quantity),
                    batch.EnteredByName,
                    batch.ApprovedByName,
                    batch.Note)));
            }
        }

        return rows
            .OrderBy(r => r.Row.BusinessDate)
            .ThenBy(r => r.Start)
            .ThenBy(r => r.Row.SessionId)
            .ThenBy(r => r.Row.ProductCode, StringComparer.Ordinal)
            .ThenBy(r => r.Row.Type)
            .Select(r => r.Row)
            .ToList();
    }

    public async Task<CurrentStockResponse> GetCurrentStockAsync(CancellationToken cancellationToken = default)
    {
        var session = await sessions.GetUnlockedAsync(cancellationToken);

        if (session is null)
        {
            return new CurrentStockResponse(CurrentStockBasis.None, null, null, null, []);
        }

        var open = session.Status == ShiftSessionStatus.Open;
        var lines = open
            ? ShiftLedger.LiveLines(session, await batches.ListBySessionAsync(session.Id, cancellationToken))
            : session.Lines;

        var items = lines
            .Select(l => new CurrentStockItemResponse(
                l.ProductId,
                l.ProductCode,
                l.ProductName,
                l.Unit,
                StockQuantity.Normalize(open ? l.Opening + l.Produced : l.Counted ?? 0)))
            .Where(i => i.Quantity != 0)
            .OrderBy(i => i.ProductCode, StringComparer.Ordinal)
            .ThenBy(i => i.ProductId)
            .ToList();

        return new CurrentStockResponse(
            open ? CurrentStockBasis.Open : CurrentStockBasis.Closed,
            session.Id,
            session.BusinessDate,
            session.ShiftName,
            items);
    }

    private static DifferenceResponse LineDifference(
        DifferenceType type,
        ShiftSession session,
        ShiftSessionLine line,
        decimal entered,
        decimal actual,
        string? approvedByName) =>
        new(
            type,
            session.BusinessDate,
            session.Id,
            session.ShiftName,
            line.ProductId,
            line.ProductCode,
            line.ProductName,
            line.Unit,
            StockQuantity.Normalize(entered),
            StockQuantity.Normalize(actual),
            StockQuantity.Normalize(actual - entered),
            session.ClosedByName ?? string.Empty,
            approvedByName,
            null);
}
