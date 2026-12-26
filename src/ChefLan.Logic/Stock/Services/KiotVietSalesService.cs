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
        var today = StockTime.Today(clock);
        var rows = await sales.ListDailyAsync(query.From ?? today, query.To ?? today, cancellationToken);
        var catalog = await CatalogAsync(cancellationToken);
        var search = string.IsNullOrWhiteSpace(query.Q) ? null : VietnameseSlugGenerator.Fold(query.Q.Trim());

        var items = rows
            .GroupBy(r => r.KiotVietCode)
            .Select(g =>
            {
                var product = catalog.GetValueOrDefault(g.Key);

                return new KiotVietSalesItemResponse(
                    g.Key,
                    g.OrderByDescending(r => r.BusinessDate).First().ProductName,
                    StockQuantity.Normalize(g.Sum(r => r.Quantity)),
                    product?.Id,
                    product?.Category?.Name);
            })
            .Where(i => i.Quantity > 0
                && (search is null
                    || VietnameseSlugGenerator.Fold(i.KiotVietCode).Contains(search, StringComparison.Ordinal)
                    || VietnameseSlugGenerator.Fold(i.Name).Contains(search, StringComparison.Ordinal)))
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

        var rows = await sales.ListSessionAsync(sessionId, cancellationToken);
        var catalog = await CatalogAsync(cancellationToken);

        var items = rows
            .Where(r => r.Quantity > 0)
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
