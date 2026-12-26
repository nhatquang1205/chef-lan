using ChefLan.Infrastructure.Services.KiotViet;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.Extensions.Options;

namespace ChefLan.Stock.API.Workers;

/// <summary>
/// Polls KiotViet at startup and every PollSeconds. Exactly one instance may run it, as the stock API does. Nothing
/// that goes wrong here may stop the host.
/// </summary>
internal sealed class KiotVietSyncWorker(
    IServiceScopeFactory scopes,
    IOptions<KiotVietOptions> options,
    ILogger<KiotVietSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SyncEnabled)
        {
            logger.LogInformation("KiotViet sales sync is off (KiotViet:Enabled and its credentials are not set).");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));

        try
        {
            do
            {
                await PollAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sync = scope.ServiceProvider.GetRequiredService<IKiotVietSalesSync>();

            await sync.RunOnceAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Only reached when even the outcome could not be stored (the database is down).
            logger.LogWarning(exception, "KiotViet sync could not run.");
        }
    }
}
