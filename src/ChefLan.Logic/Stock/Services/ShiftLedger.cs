using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Contracts;

namespace ChefLan.Logic.Stock.Services;

/// <summary>
/// The ledger rule, with no I/O: expected = opening + produced - sold - waste, final count = the incoming seller's if
/// entered else the outgoing seller's, variance = final count - expected.
/// </summary>
internal static class ShiftLedger
{
    /// <summary>Approved quantity per product. A product with approved batches is present even when they add up to 0.</summary>
    public static Dictionary<long, decimal> Produced(IEnumerable<Batch> batches) =>
        batches
            .Where(b => b.Status == BatchStatus.Approved)
            .GroupBy(b => b.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(b => b.ApprovedQuantity ?? 0));

    /// <summary>The codes of products that have opening stock or production but no count in the request.</summary>
    public static IReadOnlyList<string> MissingCounts(
        ShiftSession session,
        IReadOnlyCollection<Batch> batches,
        IReadOnlyCollection<CloseLineRequest> requested,
        IReadOnlyDictionary<long, Product> products)
    {
        var produced = Produced(batches);
        var counted = requested.Where(l => l.Counted is not null).Select(l => l.ProductId).ToHashSet();

        return session.Lines.Where(l => l.Opening > 0).Select(l => l.ProductId)
            .Union(produced.Where(p => p.Value > 0).Select(p => p.Key))
            .Where(id => !counted.Contains(id))
            .Select(id => products[id].Code)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Rewrites the session's lines from their opening stock, the approved batches and the close request: existing lines
    /// are updated, new ones added. Returns the lines left with no stock and no activity, for the caller to delete.
    /// </summary>
    public static IReadOnlyList<ShiftSessionLine> Close(
        ShiftSession session,
        IReadOnlyCollection<Batch> batches,
        IReadOnlyCollection<CloseLineRequest> requested,
        IReadOnlyCollection<WasteRequest> waste,
        IReadOnlyDictionary<long, Product> products)
    {
        var produced = Produced(batches);
        var requests = requested.ToDictionary(l => l.ProductId);
        var wasted = waste.GroupBy(w => w.ProductId).ToDictionary(g => g.Key, g => g.Sum(w => w.Quantity));
        var existing = session.Lines.ToDictionary(l => l.ProductId);
        var obsolete = new List<ShiftSessionLine>();

        foreach (var productId in existing.Keys.Union(produced.Keys).Union(requests.Keys).Union(wasted.Keys).ToList())
        {
            var line = existing.GetValueOrDefault(productId) ?? new ShiftSessionLine { ProductId = productId };
            var request = requests.GetValueOrDefault(productId);

            line.Produced = produced.GetValueOrDefault(productId);
            line.Sold = request?.Sold ?? 0;
            line.Waste = wasted.GetValueOrDefault(productId);
            line.Expected = line.Opening + line.Produced - line.Sold - line.Waste;
            line.Counted = request?.Counted ?? 0;
            line.Variance = line.Counted - line.Expected;

            var active = line.Opening > 0 || produced.ContainsKey(productId) || line.Sold > 0 || line.Waste > 0
                || line.Counted > 0;

            if (!active)
            {
                if (existing.ContainsKey(productId))
                {
                    obsolete.Add(line);
                }

                continue;
            }

            if (products.TryGetValue(productId, out var product))
            {
                Snapshot(line, product);
            }

            if (!existing.ContainsKey(productId))
            {
                session.Lines.Add(line);
            }
        }

        return obsolete;
    }

    /// <summary>
    /// Applies the incoming seller's counts to the closed session and fixes every line's final count and variance.
    /// A counted product with no line was found on the shelf and gets one.
    /// </summary>
    public static void ApplyHandover(
        ShiftSession session,
        IReadOnlyCollection<CountRequest> counts,
        IReadOnlyDictionary<long, Product> products)
    {
        var lines = session.Lines.ToDictionary(l => l.ProductId);

        foreach (var count in counts)
        {
            if (lines.TryGetValue(count.ProductId, out var line))
            {
                line.HandoverCounted = count.Quantity;
            }
            else if (count.Quantity > 0)
            {
                line = new ShiftSessionLine
                {
                    ProductId = count.ProductId,
                    Counted = 0,
                    HandoverCounted = count.Quantity,
                };
                Snapshot(line, products[count.ProductId]);
                session.Lines.Add(line);
            }
        }

        foreach (var line in session.Lines)
        {
            line.FinalCounted = line.HandoverCounted ?? line.Counted ?? 0;
            line.Variance = line.FinalCounted - line.Expected;
        }
    }

    /// <summary>The next session's opening lines: every non-zero final count of the previous one.</summary>
    public static IEnumerable<ShiftSessionLine> CarryOver(ShiftSession previous) =>
        previous.Lines
            .Where(l => l.FinalCounted is > 0)
            .Select(l => new ShiftSessionLine
            {
                ProductId = l.ProductId,
                ProductCode = l.ProductCode,
                ProductName = l.ProductName,
                Unit = l.Unit,
                Opening = l.FinalCounted!.Value,
            });

    /// <summary>The first session's opening lines: the counted starting stock.</summary>
    public static IEnumerable<ShiftSessionLine> StartingStock(
        IReadOnlyCollection<CountRequest> counts,
        IReadOnlyDictionary<long, Product> products) =>
        counts
            .Where(c => c.Quantity > 0)
            .Select(c =>
            {
                var line = new ShiftSessionLine { ProductId = c.ProductId, Opening = c.Quantity };
                Snapshot(line, products[c.ProductId]);
                return line;
            });

    /// <summary>
    /// The lines of an open session as they stand: opening stock plus what has been approved so far. Copies, so the
    /// stored lines are not touched.
    /// </summary>
    public static IReadOnlyList<ShiftSessionLine> LiveLines(ShiftSession session, IReadOnlyCollection<Batch> batches)
    {
        var produced = Produced(batches);
        var lines = session.Lines.ToDictionary(l => l.ProductId);

        return lines.Keys.Union(produced.Keys)
            .Select(productId =>
            {
                var line = lines.GetValueOrDefault(productId);
                var batch = batches.FirstOrDefault(b => b.ProductId == productId);

                return new ShiftSessionLine
                {
                    ProductId = productId,
                    ProductCode = line?.ProductCode ?? batch!.ProductCode,
                    ProductName = line?.ProductName ?? batch!.ProductName,
                    Unit = line?.Unit ?? batch!.Unit,
                    Opening = line?.Opening ?? 0,
                    Produced = produced.GetValueOrDefault(productId),
                };
            })
            .ToList();
    }

    private static void Snapshot(ShiftSessionLine line, Product product)
    {
        line.ProductCode = product.Code;
        line.ProductName = product.Name;
        line.Unit = product.Unit;
    }
}
