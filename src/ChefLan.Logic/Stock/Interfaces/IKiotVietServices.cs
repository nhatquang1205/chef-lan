using ChefLan.Commons.Results;
using ChefLan.Logic.Stock.Contracts;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IKiotVietSalesSync
{
    /// <summary>One poll. Failures are recorded and logged, not thrown.</summary>
    Task RunOnceAsync(CancellationToken cancellationToken = default);
}

public interface IKiotVietSalesService
{
    Task<KiotVietSalesResponse> GetSalesAsync(KiotVietSalesQuery query, CancellationToken cancellationToken = default);

    Task<Result<KiotVietSessionSalesResponse>> GetSessionSalesAsync(long sessionId, CancellationToken cancellationToken = default);

    Task<KiotVietStatusResponse> GetStatusAsync(CancellationToken cancellationToken = default);
}
