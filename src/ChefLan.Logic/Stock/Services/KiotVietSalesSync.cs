using ChefLan.Commons.Results;
using ChefLan.Commons.Time;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.Extensions.Logging;

namespace ChefLan.Logic.Stock.Services;

/// <summary>One poll of KiotViet: count new completed invoices, mark cancelled ones, record how it went.</summary>
internal sealed class KiotVietSalesSync(
    IKiotVietClient client,
    IKiotVietSalesRepository sales,
    IUnitOfWork unitOfWork,
    IClock clock,
    KiotVietSession session,
    ILogger<KiotVietSalesSync> logger) : IKiotVietSalesSync
{
    private const int Completed = 1;
    private const int Cancelled = 2;
    private const int MaximumPages = 1000;
    private const int LineBackfillPerRun = 50;
    private const int ErrorLength = 500;
    private const int CodeLength = 100;
    private const int NameLength = 200;

    private static readonly TimeSpan AfterMidnight = TimeSpan.FromMinutes(30);

    // How far back a poll looks: sales missed while the sync was down, and cancellations of earlier days.
    private const int CatchUpDays = 3;
    private static readonly TimeSpan AlertAfter = TimeSpan.FromMinutes(30);

    public async Task RunOnceAsync(CancellationToken cancellationToken = default)
    {
        Result result;

        try
        {
            result = await PollAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "KiotViet sync stopped on an unexpected error.");
            result = Result.Failure(Failure($"Unexpected {exception.GetType().Name}."));
        }

        if (result.IsSuccess)
        {
            await RecordSuccessAsync(cancellationToken);
        }
        else
        {
            await RecordFailureAsync(result.Error.Message, cancellationToken);
        }
    }

    private async Task<Result> PollAsync(CancellationToken cancellationToken)
    {
        var today = StockTime.Today(clock);
        var justAfterMidnight = (clock.UtcNow + StockTime.Offset).TimeOfDay < AfterMidnight;
        var from = justAfterMidnight ? today.AddDays(-1) : today;
        var earliest = today.AddDays(-CatchUpDays);

        // Catch up from the day of the last good poll, so sales made while the sync was down are not lost.
        if ((await sales.GetStateAsync(cancellationToken))?.LastSuccessAt is { } lastSuccess)
        {
            var lastDay = DateOnly.FromDateTime(lastSuccess + StockTime.Offset);
            from = lastDay < from ? lastDay : from;
        }

        from = from < earliest ? earliest : from;
        var to = today.AddDays(1);

        var completed = await ListAllAsync(from, to, Completed, cancellationToken);

        if (completed.IsFailure)
        {
            return Result.Failure(completed.Error);
        }

        var counted = (await sales.ListCountedAsync(completed.Value, cancellationToken))
            .Select(i => i.InvoiceId)
            .ToHashSet();

        foreach (var id in completed.Value.Where(id => !counted.Contains(id)))
        {
            var result = await CountAsync(id, cancellationToken);

            if (result.IsFailure)
            {
                return result;
            }
        }

        // Always the last few days: an invoice can be cancelled well after it was counted.
        var cancelled = await ListAllAsync(earliest, to, Cancelled, cancellationToken);

        if (cancelled.IsFailure)
        {
            return Result.Failure(cancelled.Error);
        }

        var toMark = (await sales.ListCountedAsync(cancelled.Value, cancellationToken))
            .Where(i => i.CancelledAt is null)
            .ToList();

        foreach (var invoice in toMark)
        {
            var result = await MarkCancelledAsync(invoice.InvoiceId, cancellationToken);

            if (result.IsFailure)
            {
                return result;
            }
        }

        return await StoreMissingLinesAsync(cancellationToken);
    }

    /// <summary>Reads again the invoices counted before their lines were stored.</summary>
    private async Task<Result> StoreMissingLinesAsync(CancellationToken cancellationToken)
    {
        foreach (var counted in await sales.ListWithoutLinesAsync(LineBackfillPerRun, cancellationToken))
        {
            // A cancelled invoice is in no total, so its lines are not worth a call.
            if (counted.CancelledAt is not null)
            {
                await sales.MarkLinesStoredAsync(counted.InvoiceId, cancellationToken);
                continue;
            }

            var detail = await GetInvoiceAsync(counted.InvoiceId, cancellationToken);

            if (detail.IsFailure)
            {
                return Result.Failure(detail.Error);
            }

            var lines = Totals(counted.InvoiceId, detail.Value.Lines);

            var written = await unitOfWork.InTransactionAsync<bool>(
                async () =>
                {
                    await sales.AddLinesAsync(counted.InvoiceId, lines, cancellationToken);
                    await sales.MarkLinesStoredAsync(counted.InvoiceId, cancellationToken);
                    return true;
                },
                cancellationToken);

            if (written.IsFailure)
            {
                return Result.Failure(written.Error);
            }
        }

        return Result.Success();
    }

    private async Task<Result> CountAsync(long id, CancellationToken cancellationToken)
    {
        var detail = await GetInvoiceAsync(id, cancellationToken);

        if (detail.IsFailure)
        {
            return Result.Failure(detail.Error);
        }

        var invoice = detail.Value;

        if (invoice.Status != Completed)
        {
            return Result.Success();
        }

        var lines = Totals(id, invoice.Lines);

        var written = await unitOfWork.InTransactionAsync<bool>(
            async () =>
            {
                var row = new KiotVietCountedInvoice
                {
                    InvoiceId = id,
                    PurchasedAt = invoice.PurchasedAtUtc,
                    BusinessDate = DateOnly.FromDateTime(invoice.PurchasedAtUtc + StockTime.Offset),
                    SessionId = await sales.FindSessionIdAsync(invoice.PurchasedAtUtc, cancellationToken),
                    CountedAt = clock.UtcNow,
                    LinesStored = true,
                };

                // False: counted by someone else in the meantime.
                if (!await sales.TryAddCountedAsync(row, cancellationToken))
                {
                    return false;
                }

                await sales.AddLinesAsync(id, lines, cancellationToken);
                return true;
            },
            cancellationToken);

        return written.IsSuccess ? Result.Success() : Result.Failure(written.Error);
    }

    private async Task<Result> MarkCancelledAsync(long invoiceId, CancellationToken cancellationToken)
    {
        var detail = await GetInvoiceAsync(invoiceId, cancellationToken);

        if (detail.IsFailure)
        {
            return Result.Failure(detail.Error);
        }

        // Guards against the list ignoring its status filter: only a cancelled invoice is ever marked.
        if (detail.Value.Status == Cancelled)
        {
            await sales.TryMarkCancelledAsync(invoiceId, clock.UtcNow, cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>One line per normalized code, to at most 3 decimals.</summary>
    private List<KiotVietSoldLine> Totals(long invoiceId, IReadOnlyList<KiotVietInvoiceLine> lines)
    {
        var totals = new List<KiotVietSoldLine>();

        foreach (var group in lines.GroupBy(l => Cut(ProductCodes.Normalize(l.ProductCode) ?? string.Empty, CodeLength)))
        {
            if (group.Key.Length == 0)
            {
                logger.LogWarning("KiotViet invoice {InvoiceId} has a line without a product code; not counted.", invoiceId);
                continue;
            }

            var sum = group.Sum(l => l.Quantity);
            var quantity = Math.Round(sum, StockQuantity.Decimals, MidpointRounding.AwayFromZero);

            if (sum != quantity)
            {
                logger.LogWarning(
                    "KiotViet invoice {InvoiceId}: quantity {Quantity} of {Code} was rounded to {Rounded}.",
                    invoiceId, sum, group.Key, quantity);
            }

            if (quantity <= 0)
            {
                continue;
            }

            var name = group.Select(l => l.ProductName?.Trim()).LastOrDefault(n => !string.IsNullOrEmpty(n)) ?? group.Key;
            totals.Add(new KiotVietSoldLine(group.Key, Cut(name, NameLength), quantity));
        }

        return totals;
    }

    private async Task<Result<IReadOnlyList<long>>> ListAllAsync(
        DateOnly from,
        DateOnly to,
        int status,
        CancellationToken cancellationToken)
    {
        // Invoices rung up while paging shift the pages, so the same id can come twice.
        var ids = new HashSet<long>();

        for (var page = 1; page <= MaximumPages; page++)
        {
            var reply = await CallAsync(
                token => client.ListInvoicesAsync(token, from, to, status, page, cancellationToken),
                "Invoice list",
                cancellationToken);

            if (reply.IsFailure)
            {
                return reply.Error;
            }

            if (KiotVietParser.ParseList(reply.Value) is not { } list)
            {
                return Failure("Invoice list: the answer was not as expected.");
            }

            ids.UnionWith(list.Items.Where(i => i.Status == status).Select(i => i.Id));

            if (page >= list.TotalPages || list.Items.Count == 0)
            {
                break;
            }
        }

        return ids.ToList();
    }

    private async Task<Result<KiotVietInvoice>> GetInvoiceAsync(long id, CancellationToken cancellationToken)
    {
        var reply = await CallAsync(
            token => client.GetInvoiceAsync(token, id, cancellationToken),
            "Invoice detail",
            cancellationToken);

        if (reply.IsFailure)
        {
            return reply.Error;
        }

        return KiotVietParser.ParseInvoice(reply.Value) is { } invoice
            ? invoice
            : Failure("Invoice detail: the answer was not as expected.");
    }

    /// <summary>The body of a successful call, signing in first when needed and once more after a 401/403.</summary>
    private async Task<Result<string>> CallAsync(
        Func<string, Task<Result<KiotVietReply>>> call,
        string name,
        CancellationToken cancellationToken)
    {
        var justSignedIn = false;

        while (true)
        {
            if (session.Token is null)
            {
                var login = await SignInAsync(cancellationToken);

                if (login.IsFailure)
                {
                    return login.Error;
                }

                justSignedIn = true;
            }

            var reply = await call(session.Token!);

            if (reply.IsFailure)
            {
                return reply.Error;
            }

            if (reply.Value.IsSuccess)
            {
                return reply.Value.Body;
            }

            if (!reply.Value.IsUnauthorized)
            {
                return Failure($"{name}: KiotViet answered {reply.Value.StatusCode}.");
            }

            session.Token = null;

            if (justSignedIn)
            {
                return Failure($"{name}: KiotViet answered {reply.Value.StatusCode} after a new sign-in.");
            }
        }
    }

    private async Task<Result> SignInAsync(CancellationToken cancellationToken)
    {
        var reply = await client.LoginAsync(cancellationToken);

        if (reply.IsFailure)
        {
            return Result.Failure(reply.Error);
        }

        if (!reply.Value.IsSuccess || KiotVietParser.ParseLoginToken(reply.Value.Body) is not { } token)
        {
            return Result.Failure(Failure($"Login refused (status {reply.Value.StatusCode})."));
        }

        session.Token = token;
        return Result.Success();
    }

    private async Task RecordSuccessAsync(CancellationToken cancellationToken)
    {
        var state = await GetOrAddStateAsync(cancellationToken);
        var recovered = state.FailingSince is not null;

        state.LastSuccessAt = clock.UtcNow;
        state.FailingSince = null;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (recovered)
        {
            logger.LogInformation("KiotViet sync recovered.");
        }
    }

    private async Task RecordFailureAsync(string reason, CancellationToken cancellationToken)
    {
        var state = await GetOrAddStateAsync(cancellationToken);
        var previousFailure = state.LastFailureAt;
        var now = clock.UtcNow;
        var since = state.FailingSince ?? now;

        state.LastFailureAt = now;
        state.LastError = Cut(reason, ErrorLength);
        state.FailingSince = since;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogWarning("KiotViet sync failed: {Reason}", reason);

        // Once per run of failures: only the first failure past the limit. Read from the stored times, so a restart
        // does not repeat it.
        if (now - since >= AlertAfter && !(previousFailure - since >= AlertAfter))
        {
            logger.LogError("KiotViet sync failing since {FailingSince:u}: {Reason}", since, reason);
        }
    }

    private async Task<KiotVietSyncState> GetOrAddStateAsync(CancellationToken cancellationToken)
    {
        var state = await sales.GetStateAsync(cancellationToken);

        if (state is null)
        {
            state = new KiotVietSyncState();
            sales.AddState(state);
        }

        return state;
    }

    private static Error Failure(string reason) => Error.Upstream("stock.kiotviet_sync_failed", reason);

    private static string Cut(string value, int length) => value.Length > length ? value[..length] : value;
}
