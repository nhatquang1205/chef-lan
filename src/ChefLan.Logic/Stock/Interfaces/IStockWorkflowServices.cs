using ChefLan.Commons.Pagination;
using ChefLan.Commons.Results;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Services;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IBatchService
{
    Task<PagedResult<BatchResponse>> ListAsync(BatchListQuery query, long actorId, CancellationToken cancellationToken = default);

    Task<Result<BatchResponse>> CreateAsync(BatchRequest request, StockActor actor, CancellationToken cancellationToken = default);

    Task<Result<BatchResponse>> UpdateAsync(long id, BatchRequest request, StockActor actor, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(long id, StockActor actor, CancellationToken cancellationToken = default);

    Task<Result<BatchResponse>> ApproveAsync(long id, ApproveBatchRequest request, StockActor actor, CancellationToken cancellationToken = default);
}

public interface IShiftSessionService
{
    Task<CurrentSessionResponse> GetCurrentAsync(CancellationToken cancellationToken = default);

    Task<Result<SessionResponse>> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<PagedResult<SessionSummaryResponse>> ListAsync(SessionListQuery query, CancellationToken cancellationToken = default);

    Task<Result<SessionResponse>> TakeOverAsync(TakeOverRequest request, StockActor actor, CancellationToken cancellationToken = default);

    Task<Result<SessionResponse>> CloseAsync(long id, CloseSessionRequest request, StockActor actor, CancellationToken cancellationToken = default);
}

public interface IStockReportService
{
    Task<SummaryReportResponse> GetSummaryAsync(DateRangeQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DifferenceResponse>> GetDifferencesAsync(DifferencesQuery query, CancellationToken cancellationToken = default);

    Task<CurrentStockResponse> GetCurrentStockAsync(CancellationToken cancellationToken = default);
}
