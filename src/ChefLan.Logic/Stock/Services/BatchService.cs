using ChefLan.Commons.Pagination;
using ChefLan.Commons.Results;
using ChefLan.Commons.Time;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Mapping;

namespace ChefLan.Logic.Stock.Services;

internal sealed class BatchService(
    IBatchRepository batches,
    IProductRepository products,
    IShiftSessionRepository sessions,
    IClock clock,
    IUnitOfWork unitOfWork) : IBatchService
{
    public async Task<PagedResult<BatchResponse>> ListAsync(
        BatchListQuery query,
        long actorId,
        CancellationToken cancellationToken = default)
    {
        var page = await batches.ListAsync(query.Status, query.Mine ? actorId : null, query, cancellationToken);

        return PagedResult<BatchResponse>.Create(
            page.Items.Select(b => b.ToResponse()).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<Result<BatchResponse>> CreateAsync(
        BatchRequest request,
        StockActor actor,
        CancellationToken cancellationToken = default)
    {
        var batch = new Batch
        {
            Status = BatchStatus.Pending,
            EnteredByUserId = actor.UserId,
            EnteredByName = actor.Name,
        };
        var applied = await ApplyAsync(batch, request, cancellationToken);

        if (applied.IsFailure)
        {
            return applied.Error;
        }

        batches.Add(batch);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return batch.ToResponse();
    }

    public async Task<Result<BatchResponse>> UpdateAsync(
        long id,
        BatchRequest request,
        StockActor actor,
        CancellationToken cancellationToken = default)
    {
        var found = await GetEditableAsync(id, actor, cancellationToken);

        if (found.IsFailure)
        {
            return found.Error;
        }

        var applied = await ApplyAsync(found.Value, request, cancellationToken);

        if (applied.IsFailure)
        {
            return applied.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return found.Value.ToResponse();
    }

    public async Task<Result> DeleteAsync(long id, StockActor actor, CancellationToken cancellationToken = default)
    {
        var found = await GetEditableAsync(id, actor, cancellationToken);

        if (found.IsFailure)
        {
            return Result.Failure(found.Error);
        }

        batches.Remove(found.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result<BatchResponse>> ApproveAsync(
        long id,
        ApproveBatchRequest request,
        StockActor actor,
        CancellationToken cancellationToken = default)
    {
        var batch = await batches.GetByIdAsync(id, cancellationToken);

        if (batch is null)
        {
            return StockErrors.BatchNotFound(id);
        }

        if (batch.Status != BatchStatus.Pending)
        {
            return StockErrors.BatchNotPending;
        }

        var session = await sessions.GetUnlockedAsync(cancellationToken);

        if (session is not { Status: ShiftSessionStatus.Open })
        {
            return StockErrors.NoOpenSession;
        }

        batch.Status = BatchStatus.Approved;
        batch.SessionId = session.Id;
        batch.ApprovedQuantity = request.Quantity ?? batch.Quantity;
        batch.ApprovedAt = clock.UtcNow;
        batch.ApprovedByUserId = actor.UserId;
        batch.ApprovedByName = actor.Name;
        session.ApprovedBatchCount++;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return batch.ToResponse();
    }

    private async Task<Result<Batch>> GetEditableAsync(long id, StockActor actor, CancellationToken cancellationToken)
    {
        var batch = await batches.GetByIdAsync(id, cancellationToken);

        if (batch is null)
        {
            return StockErrors.BatchNotFound(id);
        }

        if (!actor.IsAdmin && batch.EnteredByUserId != actor.UserId)
        {
            return StockErrors.BatchNotYours;
        }

        return batch.Status == BatchStatus.Pending ? batch : StockErrors.BatchNotPending;
    }

    private async Task<Result> ApplyAsync(Batch batch, BatchRequest request, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(request.ProductId, cancellationToken);

        if (product is null)
        {
            return Result.Failure(StockErrors.UnknownProduct(request.ProductId));
        }

        // A waiting batch may still be edited after its product is switched off.
        if (!StockTracking.Accepts(product, alreadyThere: batch.ProductId == product.Id))
        {
            return Result.Failure(StockErrors.ProductNotTracked(product.Code));
        }

        batch.ProductId = product.Id;
        batch.ProductCode = product.Code;
        batch.ProductName = product.Name;
        batch.Unit = product.Unit;
        batch.Quantity = request.Quantity;
        batch.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        return Result.Success();
    }
}
