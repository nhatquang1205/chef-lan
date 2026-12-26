using ChefLan.Commons.Results;
using ChefLan.Commons.Text;
using ChefLan.Commons.Time;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;

namespace ChefLan.Logic.Stock.Services;

internal sealed class KiotVietSalesService(
    IKiotVietSalesRepository sales,
    IProductRepository products,
    IShiftSessionRepository sessions,
    IKiotVietSettings settings,
    IClock clock) : IKiotVietSalesService
{
    public async Task<KiotVietSalesResponse> GetSalesAsync(
        KiotVietSalesQuery query,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = Span(query);
        var rows = await sales.SumSoldAsync(from, to, cancellationToken);
        var catalog = await CatalogAsync(cancellationToken);
        var search = string.IsNullOrWhiteSpace(query.Q) ? null : VietnameseSlugGenerator.Fold(query.Q.Trim());

        var items = rows
            .Select(r => (Row: r, Product: catalog.GetValueOrDefault(r.KiotVietCode)))
            .Where(x => (query.CategoryId is null || x.Product?.CategoryId == query.CategoryId)
                && (query.Uncategorized != true || x.Product is null))
            .Select(x => new KiotVietSalesItemResponse(
                x.Row.KiotVietCode,
                x.Row.ProductName,
                StockQuantity.Normalize(x.Row.Quantity),
                x.Product?.Id,
                x.Product?.Category?.Name))
            .Where(i => search is null
                || VietnameseSlugGenerator.Fold(i.KiotVietCode).Contains(search, StringComparison.Ordinal)
                || VietnameseSlugGenerator.Fold(i.Name).Contains(search, StringComparison.Ordinal))
            .OrderByDescending(i => i.Quantity)
            .ThenBy(i => VietnameseSlugGenerator.Fold(i.Name), StringComparer.Ordinal)
            .ThenBy(i => i.KiotVietCode, StringComparer.Ordinal)
            .ToList();

        return new KiotVietSalesResponse(items, StockQuantity.Normalize(items.Sum(i => i.Quantity)), await SyncAsync(cancellationToken));
    }

    public async Task<Result<KiotVietSessionSalesResponse>> GetSessionSalesAsync(
        long sessionId,
        CancellationToken cancellationToken = default)
    {
        if (await sessions.GetByIdAsync(sessionId, cancellationToken) is null)
        {
            return StockErrors.SessionNotFound(sessionId);
        }

        var rows = await sales.SumSoldInSessionAsync(sessionId, cancellationToken);
        var catalog = await CatalogAsync(cancellationToken);

        var items = rows
            .OrderByDescending(r => r.Quantity)
            .ThenBy(r => VietnameseSlugGenerator.Fold(r.ProductName), StringComparer.Ordinal)
            .ThenBy(r => r.KiotVietCode, StringComparer.Ordinal)
            .Select(r => new KiotVietSessionSaleItemResponse(
                r.KiotVietCode, r.ProductName, StockQuantity.Normalize(r.Quantity), catalog.GetValueOrDefault(r.KiotVietCode)?.Id))
            .ToList();

        return new KiotVietSessionSalesResponse(items, await SyncAsync(cancellationToken));
    }

    public async Task<KiotVietStatusResponse> GetStatusAsync(CancellationToken cancellationToken = default) =>
        new(await SyncAsync(cancellationToken));

    /// <summary>The queried span of shop time as [from, to) in UTC.</summary>
    private (DateTime From, DateTime To) Span(KiotVietSalesQuery query)
    {
        var today = StockTime.Today(clock);
        var from = query.From ?? today;
        var to = query.To ?? today;

        var start = from.DayNumber * TimeSpan.TicksPerDay + (query.FromTime?.Ticks ?? 0);
        var end = to.DayNumber * TimeSpan.TicksPerDay + (query.ToTime?.Ticks ?? TimeSpan.TicksPerDay);

        return (ToUtc(start), ToUtc(end));
    }

    // Clamped: the first and last day of the calendar would otherwise overflow.
    private static DateTime ToUtc(long shopTicks) =>
        new(Math.Clamp(shopTicks - StockTime.Offset.Ticks, 0, DateTime.MaxValue.Ticks), DateTimeKind.Utc);

    /// <summary>Live products by KiotViet code, with their category.</summary>
    private async Task<Dictionary<string, Product>> CatalogAsync(CancellationToken cancellationToken) =>
        (await products.ListAsync(null, null, null, cancellationToken))
            .Where(p => p.KiotVietCode is not null)
            .ToDictionary(p => p.KiotVietCode!);

    private async Task<KiotVietSyncResponse> SyncAsync(CancellationToken cancellationToken)
    {
        var state = await sales.GetStateAsync(cancellationToken);

        return new KiotVietSyncResponse(
            settings.SyncEnabled,
            state?.LastSuccessAt,
            state?.LastFailureAt,
            state?.FailingSince is not null);
    }
}
