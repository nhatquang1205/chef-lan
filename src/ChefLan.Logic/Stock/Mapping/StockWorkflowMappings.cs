using System.Globalization;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Services;

namespace ChefLan.Logic.Stock.Mapping;

internal static class StockWorkflowMappings
{
    public static BatchResponse ToResponse(this Batch batch) =>
        new(
            batch.Id,
            batch.ProductId,
            batch.ProductCode,
            batch.ProductName,
            batch.Unit,
            StockQuantity.Normalize(batch.Quantity),
            batch.Note,
            batch.Status,
            batch.SessionId,
            StockQuantity.Normalize(batch.ApprovedQuantity),
            batch.ApprovedAt,
            batch.ApprovedByName,
            batch.EnteredByUserId,
            batch.EnteredByName,
            batch.CreatedAt);

    public static SessionLineResponse ToResponse(this ShiftSessionLine line) =>
        new(
            line.ProductId,
            line.ProductCode,
            line.ProductName,
            line.Unit,
            StockQuantity.Normalize(line.Opening),
            StockQuantity.Normalize(line.Produced),
            StockQuantity.Normalize(line.Sold),
            StockQuantity.Normalize(line.Waste),
            StockQuantity.Normalize(line.Expected),
            StockQuantity.Normalize(line.Counted),
            StockQuantity.Normalize(line.HandoverCounted),
            StockQuantity.Normalize(line.FinalCounted),
            StockQuantity.Normalize(line.Variance));

    public static WasteEntryResponse ToResponse(this WasteEntry entry) =>
        new(
            entry.Id,
            entry.ProductId,
            entry.ProductCode,
            entry.ProductName,
            entry.Unit,
            StockQuantity.Normalize(entry.Quantity),
            entry.Reason,
            entry.Note);

    /// <param name="batches">The batches approved into this session.</param>
    public static SessionResponse ToResponse(this ShiftSession session, IReadOnlyCollection<Batch> batches)
    {
        var lines = session.Status == ShiftSessionStatus.Open
            ? ShiftLedger.LiveLines(session, batches)
            : session.Lines;

        return new(
            session.Id,
            session.BusinessDate,
            session.ShiftId,
            session.ShiftName,
            session.ShiftStartTime.ToString(StockMappings.TimeFormat, CultureInfo.InvariantCulture),
            session.ShiftEndTime.ToString(StockMappings.TimeFormat, CultureInfo.InvariantCulture),
            session.Status,
            session.PreviousSessionId,
            session.OpenedAt,
            session.OpenedByName,
            session.ClosedAt,
            session.ClosedByName,
            session.LockedAt,
            session.LockedByName,
            lines.OrderBy(l => l.ProductCode, StringComparer.Ordinal).ThenBy(l => l.ProductId)
                .Select(l => l.ToResponse()).ToList(),
            batches.OrderBy(b => b.ApprovedAt).ThenBy(b => b.Id).Select(b => b.ToResponse()).ToList(),
            session.Waste.OrderBy(w => w.ProductCode, StringComparer.Ordinal).ThenBy(w => w.Id)
                .Select(w => w.ToResponse()).ToList());
    }

    public static SessionSummaryResponse ToSummary(this ShiftSession session) =>
        new(
            session.Id,
            session.BusinessDate,
            session.ShiftName,
            session.Status,
            session.OpenedByName,
            session.ClosedByName,
            session.LockedByName,
            session.Lines.Count(l => l.Variance is not null and not 0));
}
