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

internal sealed class ShiftSessionService(
    IShiftSessionRepository sessions,
    IBatchRepository batches,
    IProductRepository products,
    IShiftRepository shifts,
    IClock clock,
    IUnitOfWork unitOfWork) : IShiftSessionService
{
    public async Task<CurrentSessionResponse> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        var session = await sessions.GetUnlockedAsync(cancellationToken);

        return new CurrentSessionResponse(session is null ? null : await ToResponseAsync(session, cancellationToken));
    }

    public async Task<Result<SessionResponse>> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var session = await sessions.GetByIdAsync(id, cancellationToken);

        return session is null
            ? StockErrors.SessionNotFound(id)
            : await ToResponseAsync(session, cancellationToken);
    }

    public async Task<PagedResult<SessionSummaryResponse>> ListAsync(
        SessionListQuery query,
        CancellationToken cancellationToken = default)
    {
        // The validator has already required both dates.
        var page = await sessions.ListAsync(query.From!.Value, query.To!.Value, query, cancellationToken);

        return PagedResult<SessionSummaryResponse>.Create(
            page.Items.Select(s => s.ToSummary()).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<Result<SessionResponse>> TakeOverAsync(
        TakeOverRequest request,
        StockActor actor,
        CancellationToken cancellationToken = default)
    {
        var counts = request.Counts ?? [];
        var shift = await shifts.GetByIdAsync(request.ShiftId, cancellationToken);

        if (shift is null)
        {
            return StockErrors.UnknownShift(request.ShiftId);
        }

        var previous = await sessions.GetUnlockedAsync(cancellationToken);

        if (previous?.Status == ShiftSessionStatus.Open)
        {
            return StockErrors.SessionStillOpen;
        }

        var today = StockTime.Today(clock);

        if (previous is not null
            && (today < previous.BusinessDate
                || (today == previous.BusinessDate && shift.StartTime <= previous.ShiftStartTime)))
        {
            return StockErrors.ShiftOrder;
        }

        // A shift whose hours were edited could otherwise be opened twice on a date.
        if (await sessions.ExistsAsync(today, shift.Id, cancellationToken))
        {
            return StockErrors.ShiftOrder;
        }

        var catalog = await LookupAsync(counts.Select(c => c.ProductId), cancellationToken);
        var onHandover = previous?.Lines.Select(l => l.ProductId).ToHashSet() ?? [];

        if (CheckNewEntries(counts.Select(c => c.ProductId), onHandover, catalog) is { } refused)
        {
            return refused;
        }

        var now = clock.UtcNow;
        var session = new ShiftSession
        {
            BusinessDate = today,
            ShiftId = shift.Id,
            ShiftName = shift.Name,
            ShiftStartTime = shift.StartTime,
            ShiftEndTime = shift.EndTime,
            Status = ShiftSessionStatus.Open,
            SalesSource = SalesSource.Manual,
            PreviousSessionId = previous?.Id,
            OpenedAt = now,
            OpenedByUserId = actor.UserId,
            OpenedByName = actor.Name,
        };

        // Two saves in one transaction: the previous session must be locked before the new one is inserted, or the
        // one-unlocked index refuses it.
        var saved = await unitOfWork.InTransactionAsync<ShiftSession>(
            async () =>
            {
                if (previous is null)
                {
                    session.Lines.AddRange(ShiftLedger.StartingStock(counts, catalog));
                }
                else
                {
                    ShiftLedger.ApplyHandover(previous, counts, catalog);
                    previous.Status = ShiftSessionStatus.Locked;
                    previous.LockedAt = now;
                    previous.LockedByUserId = actor.UserId;
                    previous.LockedByName = actor.Name;
                    await unitOfWork.SaveChangesAsync(cancellationToken);

                    session.Lines.AddRange(ShiftLedger.CarryOver(previous));
                }

                sessions.Add(session);
                await unitOfWork.SaveChangesAsync(cancellationToken);

                return session;
            },
            cancellationToken);

        return saved.IsFailure ? saved.Error : saved.Value.ToResponse([]);
    }

    public async Task<Result<SessionResponse>> CloseAsync(
        long id,
        CloseSessionRequest request,
        StockActor actor,
        CancellationToken cancellationToken = default)
    {
        // Read the session before its batches: an approval in between changes its row version and fails the save.
        var session = await sessions.GetByIdAsync(id, cancellationToken);

        if (session is null)
        {
            return StockErrors.SessionNotFound(id);
        }

        if (session.Status == ShiftSessionStatus.Locked)
        {
            return StockErrors.SessionLocked;
        }

        if (session.Status == ShiftSessionStatus.Open && await batches.AnyPendingAsync(cancellationToken))
        {
            return StockErrors.BatchesPending;
        }

        var lines = request.Lines ?? [];
        var waste = request.Waste ?? [];
        var approved = await batches.ListBySessionAsync(session.Id, cancellationToken);
        var requested = lines.Select(l => l.ProductId).Union(waste.Select(w => w.ProductId)).ToList();
        var inSession = session.Lines.Select(l => l.ProductId).Union(approved.Select(b => b.ProductId)).ToHashSet();
        var catalog = await LookupAsync(requested.Union(inSession), cancellationToken);

        if (CheckNewEntries(requested, inSession, catalog) is { } refused)
        {
            return refused;
        }

        var missing = ShiftLedger.MissingCounts(session, approved, lines, catalog);

        if (missing.Count > 0)
        {
            return StockErrors.CountMissing(missing);
        }

        foreach (var line in ShiftLedger.Close(session, approved, lines, waste, catalog))
        {
            sessions.RemoveLine(session, line);
        }

        foreach (var entry in session.Waste.ToList())
        {
            sessions.RemoveWaste(session, entry);
        }

        session.Waste.AddRange(waste.Select(w =>
        {
            var product = catalog[w.ProductId];

            return new WasteEntry
            {
                ProductId = w.ProductId,
                ProductCode = product.Code,
                ProductName = product.Name,
                Unit = product.Unit,
                Quantity = w.Quantity,
                Reason = w.Reason,
                Note = string.IsNullOrWhiteSpace(w.Note) ? null : w.Note.Trim(),
            };
        }));

        session.Status = ShiftSessionStatus.Closed;
        session.ClosedAt = clock.UtcNow;
        session.ClosedByUserId = actor.UserId;
        session.ClosedByName = actor.Name;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return session.ToResponse(approved);
    }

    /// <summary>Products already in the session always pass; any other must exist, not be deleted and be tracked.</summary>
    private static Error? CheckNewEntries(
        IEnumerable<long> productIds,
        IReadOnlySet<long> inSession,
        IReadOnlyDictionary<long, Product> catalog)
    {
        foreach (var productId in productIds)
        {
            var alreadyThere = inSession.Contains(productId);
            var product = catalog.GetValueOrDefault(productId);

            if (!alreadyThere && product is not { IsDeleted: false })
            {
                return StockErrors.UnknownProduct(productId);
            }

            if (product is not null && !StockTracking.Accepts(product, alreadyThere))
            {
                return StockErrors.ProductNotTracked(product.Code);
            }
        }

        return null;
    }

    private async Task<SessionResponse> ToResponseAsync(ShiftSession session, CancellationToken cancellationToken) =>
        session.ToResponse(await batches.ListBySessionAsync(session.Id, cancellationToken));

    private async Task<Dictionary<long, Product>> LookupAsync(
        IEnumerable<long> ids,
        CancellationToken cancellationToken) =>
        (await products.GetByIdsIncludingDeletedAsync(ids.Distinct().ToList(), cancellationToken))
            .ToDictionary(p => p.Id);
}
