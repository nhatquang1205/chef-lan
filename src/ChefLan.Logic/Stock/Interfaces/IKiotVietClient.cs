using ChefLan.Commons.Results;

namespace ChefLan.Logic.Stock.Interfaces;

/// <summary>An HTTP answer from KiotViet, whatever its status.</summary>
public sealed record KiotVietReply(int StatusCode, string Body)
{
    public bool IsSuccess => StatusCode is >= 200 and < 300;

    public bool IsUnauthorized => StatusCode is 401 or 403;
}

/// <summary>
/// The raw calls to KiotViet FnB's internal web API: configuration and headers only, no decisions. A failure result
/// means no answer arrived. Response bodies are never logged.
/// </summary>
public interface IKiotVietClient
{
    Task<Result<KiotVietReply>> LoginAsync(CancellationToken cancellationToken = default);

    /// <summary>One page of the invoices with that status, purchased on <paramref name="from"/> up to the start of <paramref name="to"/>.</summary>
    Task<Result<KiotVietReply>> ListInvoicesAsync(
        string token,
        DateOnly from,
        DateOnly to,
        int status,
        int page,
        CancellationToken cancellationToken = default);

    Task<Result<KiotVietReply>> GetInvoiceAsync(string token, long invoiceId, CancellationToken cancellationToken = default);
}
