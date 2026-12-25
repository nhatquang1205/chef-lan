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
             INSERT INTO stock.kiotviet_counted_invoices (invoice_id, purchased_at, business_date, session_id, counted_at)
             VALUES ({invoice.InvoiceId}, {invoice.PurchasedAt}, {invoice.BusinessDate}, {invoice.SessionId}, {invoice.CountedAt})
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

    public async Task AddSalesAsync(
        DateOnly businessDate,
        long? sessionId,
        IReadOnlyList<KiotVietSoldLine> lines,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        foreach (var line in lines)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                 INSERT INTO stock.kiotviet_daily_sales AS t (business_date, kiotviet_code, product_name, quantity, updated_at)
                 VALUES ({businessDate}, {line.KiotVietCode}, {line.ProductName}, {line.Quantity}, {now})
                 ON CONFLICT (business_date, kiotviet_code) DO UPDATE
                 SET product_name = EXCLUDED.product_name, quantity = t.quantity + EXCLUDED.quantity, updated_at = EXCLUDED.updated_at
                 """,
                cancellationToken);

            if (sessionId is { } session)
            {
                await context.Database.ExecuteSqlAsync(
                    $"""
                     INSERT INTO stock.kiotviet_session_sales AS t (session_id, kiotviet_code, product_name, quantity)
                     VALUES ({session}, {line.KiotVietCode}, {line.ProductName}, {line.Quantity})
                     ON CONFLICT (session_id, kiotviet_code) DO UPDATE
                     SET product_name = EXCLUDED.product_name, quantity = t.quantity + EXCLUDED.quantity
                     """,
                    cancellationToken);
            }
        }
    }

    public async Task SubtractSalesAsync(
        DateOnly businessDate,
        long? sessionId,
        IReadOnlyList<KiotVietSoldLine> lines,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        foreach (var line in lines)
        {
            await context.KiotVietDailySales
                .Where(s => s.BusinessDate == businessDate && s.KiotVietCode == line.KiotVietCode)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(s => s.Quantity, s => s.Quantity > line.Quantity ? s.Quantity - line.Quantity : 0)
                        .SetProperty(s => s.UpdatedAt, now),
                    cancellationToken);

            if (sessionId is { } session)
            {
                await context.KiotVietSessionSales
                    .Where(s => s.SessionId == session && s.KiotVietCode == line.KiotVietCode)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(
                            s => s.Quantity, s => s.Quantity > line.Quantity ? s.Quantity - line.Quantity : 0),
                        cancellationToken);
            }
        }
    }

    public Task<int> DeleteCountedBeforeAsync(DateTime purchasedBefore, CancellationToken cancellationToken = default) =>
        context.KiotVietCountedInvoices
            .Where(i => i.PurchasedAt < purchasedBefore)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<KiotVietSyncState?> GetStateAsync(CancellationToken cancellationToken = default) =>
        context.KiotVietSyncStates.FirstOrDefaultAsync(
            s => s.Id == KiotVietSyncState.SingletonId, cancellationToken);

    public void AddState(KiotVietSyncState state) => context.KiotVietSyncStates.Add(state);

    public async Task<IReadOnlyList<KiotVietDailySale>> ListDailyAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await context.KiotVietDailySales
            .AsNoTracking()
            .Where(s => s.BusinessDate >= from && s.BusinessDate <= to)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<KiotVietSessionSale>> ListSessionAsync(
        long sessionId,
        CancellationToken cancellationToken = default) =>
        await context.KiotVietSessionSales
            .AsNoTracking()
            .Where(s => s.SessionId == sessionId)
            .ToListAsync(cancellationToken);
}
