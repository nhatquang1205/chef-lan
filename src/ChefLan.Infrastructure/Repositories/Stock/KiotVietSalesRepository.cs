using ChefLan.DB.Contexts;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Queries;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Stock;

/// <summary>
/// The writes are single SQL statements, outside the change tracker, so a rolled back or retried transaction leaves
/// nothing behind in the context.
/// </summary>
internal sealed class KiotVietSalesRepository(StockDbContext context) : IKiotVietSalesRepository
{
    public async Task<IReadOnlyList<KiotVietCountedInvoice>> ListCountedAsync(
        IReadOnlyCollection<long> invoiceIds,
        CancellationToken cancellationToken = default) =>
        await context.KiotVietCountedInvoices
            .AsNoTracking()
            .Where(i => invoiceIds.Contains(i.InvoiceId))
            .ToListAsync(cancellationToken);

    public async Task<bool> TryAddCountedAsync(
        KiotVietCountedInvoice invoice,
        CancellationToken cancellationToken = default) =>
        await context.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO stock.kiotviet_counted_invoices
                 (invoice_id, purchased_at, business_date, session_id, counted_at, lines_stored)
             VALUES ({invoice.InvoiceId}, {invoice.PurchasedAt}, {invoice.BusinessDate}, {invoice.SessionId},
                 {invoice.CountedAt}, {invoice.LinesStored})
             ON CONFLICT (invoice_id) DO NOTHING
             """,
            cancellationToken) == 1;

    public async Task<bool> TryMarkCancelledAsync(
        long invoiceId,
        DateTime cancelledAt,
        CancellationToken cancellationToken = default) =>
        await context.KiotVietCountedInvoices
            .Where(i => i.InvoiceId == invoiceId && i.CancelledAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.CancelledAt, cancelledAt), cancellationToken) == 1;

    public async Task<long?> FindSessionIdAsync(DateTime at, CancellationToken cancellationToken = default) =>
        await context.ShiftSessions
            .RunningAt(at)
            .Select(s => (long?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddLinesAsync(
        long invoiceId,
        IReadOnlyList<KiotVietSoldLine> lines,
        CancellationToken cancellationToken = default)
    {
        foreach (var line in lines)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO stock.kiotviet_invoice_lines (invoice_id, kiotviet_code, product_name, quantity)
                 VALUES ({invoiceId}, {line.KiotVietCode}, {line.ProductName}, {line.Quantity})
                 ON CONFLICT (invoice_id, kiotviet_code) DO NOTHING
                 """,
                cancellationToken);
        }
    }

    public async Task<IReadOnlyList<KiotVietCountedInvoice>> ListWithoutLinesAsync(
        int limit,
        CancellationToken cancellationToken = default) =>
        await context.KiotVietCountedInvoices
            .AsNoTracking()
            .Where(i => !i.LinesStored)
            .OrderBy(i => i.PurchasedAt)
            .ThenBy(i => i.InvoiceId)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task MarkLinesStoredAsync(long invoiceId, CancellationToken cancellationToken = default) =>
        context.KiotVietCountedInvoices
            .Where(i => i.InvoiceId == invoiceId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.LinesStored, true), cancellationToken);

    public Task<KiotVietSyncState?> GetStateAsync(CancellationToken cancellationToken = default) =>
        context.KiotVietSyncStates.FirstOrDefaultAsync(
            s => s.Id == KiotVietSyncState.SingletonId, cancellationToken);

    public void AddState(KiotVietSyncState state) => context.KiotVietSyncStates.Add(state);

    public async Task<IReadOnlyList<KiotVietSoldLine>> SumSoldAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default) =>
        ToSoldLines(await context.Database
            .SqlQuery<SoldRow>(
                $"""
                 SELECT l.kiotviet_code AS code,
                        (array_agg(l.product_name ORDER BY i.purchased_at DESC, i.invoice_id DESC))[1] AS name,
                        sum(l.quantity) AS quantity
                 FROM stock.kiotviet_invoice_lines l
                 JOIN stock.kiotviet_counted_invoices i ON i.invoice_id = l.invoice_id
                 WHERE i.cancelled_at IS NULL AND i.purchased_at >= {from} AND i.purchased_at < {to}
                 GROUP BY l.kiotviet_code
                 """)
            .ToListAsync(cancellationToken));

    public async Task<IReadOnlyList<KiotVietSoldLine>> SumSoldInSessionAsync(
        long sessionId,
        CancellationToken cancellationToken = default) =>
        ToSoldLines(await context.Database
            .SqlQuery<SoldRow>(
                $"""
                 SELECT l.kiotviet_code AS code,
                        (array_agg(l.product_name ORDER BY i.purchased_at DESC, i.invoice_id DESC))[1] AS name,
                        sum(l.quantity) AS quantity
                 FROM stock.kiotviet_invoice_lines l
                 JOIN stock.kiotviet_counted_invoices i ON i.invoice_id = l.invoice_id
                 WHERE i.cancelled_at IS NULL AND i.session_id = {sessionId}
                 GROUP BY l.kiotviet_code
                 """)
            .ToListAsync(cancellationToken));

    private static List<KiotVietSoldLine> ToSoldLines(List<SoldRow> rows) =>
        rows.Select(r => new KiotVietSoldLine(r.Code, r.Name, r.Quantity)).ToList();

    private sealed record SoldRow(string Code, string Name, decimal Quantity);
}
