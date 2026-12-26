using System.Text.Json;
using ChefLan.Commons.Pagination;
using ChefLan.Commons.Results;
using ChefLan.Commons.Time;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Services;
using ChefLan.Logic.Stock.Validators;

namespace ChefLan.Logic.Tests;

public sealed class StockWorkflowTests
{
    private static readonly StockActor Baker = new(1, "Bình", false);
    private static readonly StockActor OtherBaker = new(2, "Hoa", false);
    private static readonly StockActor Seller = new(3, "Lan", false);
    private static readonly StockActor NextSeller = new(4, "Mai", false);
    private static readonly StockActor Admin = new(5, "Admin", true);

    private readonly FakeStock _catalog = new();
    private readonly FakeWorkflow _store = new();
    private readonly long _bread;
    private readonly long _cake;
    private readonly long _morning;
    private readonly long _evening;

    public StockWorkflowTests()
    {
        var bread = new Product { Code = "BM", Name = "Bánh mì", Unit = "cái" };
        var cake = new Product { Code = "BK", Name = "Bánh kem", Unit = "hộp" };
        _catalog.Add(bread);
        _catalog.Add(cake);

        var morning = new Shift { Name = "Sáng", StartTime = new(6, 0), EndTime = new(14, 0) };
        var evening = new Shift { Name = "Chiều", StartTime = new(14, 0), EndTime = new(22, 0) };
        _catalog.ShiftRepository.Add(morning);
        _catalog.ShiftRepository.Add(evening);
        _catalog.SaveChangesAsync().Wait();

        (_bread, _cake, _morning, _evening) = (bread.Id, cake.Id, morning.Id, evening.Id);
    }

    private BatchService Batches => new(_store, _catalog, _store, _store, _store);

    private ShiftSessionService Sessions => new(_store, _store, _catalog, _catalog.ShiftRepository, _store, _store);

    private StockReportService Reports => new(_store, _store);

    private async Task<SessionResponse> TakeOver(long shift, params (long Product, decimal Quantity)[] counts) =>
        (await Sessions.TakeOverAsync(
            new(shift, counts.Select(c => new CountRequest(c.Product, c.Quantity)).ToList()), Seller)).Value;

    private async Task<BatchResponse> Bake(long product, decimal quantity, StockActor? actor = null) =>
        (await Batches.CreateAsync(new(product, quantity, null), actor ?? Baker)).Value;

    private Task<Result<BatchResponse>> Approve(long batch, decimal? quantity = null) =>
        Batches.ApproveAsync(batch, new(quantity), Seller);

    private Task<Result<SessionResponse>> Close(
        long session,
        CloseLineRequest[] lines,
        params WasteRequest[] waste) =>
        Sessions.CloseAsync(session, new(lines, waste), Seller);

    private static SessionLineResponse Line(SessionResponse session, long product) =>
        session.Lines.Single(l => l.ProductId == product);

    private static DateRangeQuery Range => new() { From = new(2026, 1, 1), To = new(2026, 12, 31) };

    [Fact]
    public void Business_date_is_the_shop_date() =>
        Assert.Equal(
            new DateOnly(2026, 3, 2),
            StockTime.Today(new FixedClock { UtcNow = new(2026, 3, 1, 17, 30, 0, DateTimeKind.Utc) }));

    [Fact]
    public async Task First_take_over_counts_the_starting_stock()
    {
        var session = await TakeOver(_morning, (_bread, 10), (_cake, 0));

        Assert.Equal(ShiftSessionStatus.Open, session.Status);
        Assert.Null(session.PreviousSessionId);
        Assert.Equal((_bread, 10), Assert.Single(session.Lines.Select(l => (l.ProductId, l.Opening))));
        Assert.Null(Line(session, _bread).Counted);
    }

    [Fact]
    public async Task Ledger_adds_up_at_close()
    {
        var session = await TakeOver(_morning, (_bread, 10));
        await Approve((await Bake(_bread, 30)).Id);
        await Approve((await Bake(_bread, 20)).Id, 18);

        var closed = await Close(
            session.Id,
            [new(_bread, 40, 12)],
            new WasteRequest(_bread, 2, WasteReason.Expired, null),
            new WasteRequest(_bread, 3, WasteReason.Damaged, " rơi "));

        var line = Line(closed.Value, _bread);
        Assert.Equal((10, 48, 40, 5, 13, 12, -1), (line.Opening, line.Produced, line.Sold, line.Waste, line.Expected, line.Counted, line.Variance));
        Assert.Null(line.FinalCounted);
        Assert.Equal(ShiftSessionStatus.Closed, closed.Value.Status);
        Assert.Equal("rơi", closed.Value.Waste.Single(w => w.Reason == WasteReason.Damaged).Note);
        Assert.Equal(2, closed.Value.Batches.Count);
    }

    [Fact]
    public async Task Products_with_stock_or_production_must_be_counted()
    {
        var session = await TakeOver(_morning, (_bread, 10));
        await Approve((await Bake(_cake, 5)).Id);

        var refused = await Close(session.Id, [new(_bread, 1, null)]);

        Assert.Equal(("stock.count_missing", ErrorType.Validation), (refused.Error.Code, refused.Error.Type));
        Assert.Contains("BK, BM", refused.Error.Message);
        Assert.True((await Close(session.Id, [new(_bread, 10, 0), new(_cake, 5, 0)])).IsSuccess);
    }

    [Fact]
    public async Task Close_waits_for_every_batch()
    {
        var session = await TakeOver(_morning);
        var batch = await Bake(_bread, 5);

        Assert.Equal(StockErrors.BatchesPending, (await Close(session.Id, [])).Error);

        await Approve(batch.Id);

        Assert.True((await Close(session.Id, [new(_bread, 0, 5)])).IsSuccess);
    }

    [Fact]
    public async Task Correction_replaces_lines_and_waste_until_the_next_take_over()
    {
        var session = await TakeOver(_morning, (_bread, 10));
        await Close(session.Id, [new(_bread, 1, 9), new(_cake, 0, 2)], new WasteRequest(_bread, 4, WasteReason.Other, null));

        // A batch baked after the close does not block the correction.
        await Bake(_bread, 3);
        var corrected = await Close(session.Id, [new(_bread, 8, 2)]);

        var line = Assert.Single(corrected.Value.Lines);
        Assert.Equal((8, 0, 2, 2, 0), (line.Sold, line.Waste, line.Expected, line.Counted, line.Variance));
        Assert.Empty(corrected.Value.Waste);

        await TakeOver(_evening);

        Assert.Equal(StockErrors.SessionLocked, (await Close(session.Id, [new(_bread, 8, 2)])).Error);
    }

    [Fact]
    public async Task Unknown_products_are_refused_but_one_deleted_mid_shift_can_be_closed()
    {
        var session = await TakeOver(_morning, (_bread, 3));

        Assert.Equal("stock.unknown_product", (await Close(session.Id, [new(_bread, 0, 3), new(999, 1, 1)])).Error.Code);

        _catalog.Remove(_catalog.Items.Single(p => p.Id == _bread));
        _catalog.Remove(_catalog.Items.Single(p => p.Id == _cake));

        Assert.Equal("stock.unknown_product", (await Close(session.Id, [new(_bread, 0, 3), new(_cake, 1, 0)])).Error.Code);
        Assert.True((await Close(session.Id, [new(_bread, 1, 2)])).IsSuccess);
    }

    [Fact]
    public async Task Take_over_locks_the_previous_session_and_carries_the_final_counts()
    {
        var first = await TakeOver(_morning, (_bread, 10), (_cake, 1));
        await Close(first.Id, [new(_bread, 4, 6), new(_cake, 1, 0)]);

        var next = (await Sessions.TakeOverAsync(new(_evening, [new(_bread, 5)]), NextSeller)).Value;

        var locked = (await Sessions.GetAsync(first.Id)).Value;
        Assert.Equal((ShiftSessionStatus.Locked, "Mai"), (locked.Status, locked.LockedByName));
        var line = Line(locked, _bread);
        Assert.Equal((6, 5, 5, -1), (line.Counted, line.HandoverCounted, line.FinalCounted, line.Variance));
        Assert.Equal((null, 0, 0), (Line(locked, _cake).HandoverCounted, Line(locked, _cake).FinalCounted, Line(locked, _cake).Variance));

        Assert.Equal(first.Id, next.PreviousSessionId);
        Assert.Equal((_bread, 5), Assert.Single(next.Lines.Select(l => (l.ProductId, l.Opening))));
    }

    [Fact]
    public async Task A_product_found_only_at_take_over_shows_as_variance()
    {
        var first = await TakeOver(_morning);
        await Close(first.Id, []);

        var next = await TakeOver(_evening, (_cake, 2));

        var line = Line((await Sessions.GetAsync(first.Id)).Value, _cake);
        Assert.Equal((0, 0, 0, 2, 2, 2), (line.Opening, line.Expected, line.Counted, line.HandoverCounted, line.FinalCounted, line.Variance));
        Assert.Equal(2, Line(next, _cake).Opening);
    }

    [Fact]
    public async Task Take_over_is_refused_while_open_or_out_of_order()
    {
        var first = await TakeOver(_evening);

        Task<Result<SessionResponse>> Next(long shift) => Sessions.TakeOverAsync(new(shift, null), NextSeller);

        Assert.Equal(StockErrors.SessionStillOpen, (await Next(_morning)).Error);

        await Close(first.Id, []);

        Assert.Equal(StockErrors.ShiftOrder, (await Next(_evening)).Error);
        Assert.Equal(StockErrors.ShiftOrder, (await Next(_morning)).Error);
        Assert.Equal("stock.unknown_shift", (await Next(999)).Error.Code);

        // Even a later shift is refused on an earlier date.
        _store.UtcNow = _store.UtcNow.AddDays(-1);
        Assert.Equal(StockErrors.ShiftOrder, (await Next(_evening)).Error);

        _store.UtcNow = _store.UtcNow.AddDays(2);
        Assert.True((await Next(_morning)).IsSuccess);
    }

    [Fact]
    public async Task A_batch_is_changed_only_by_its_baker_or_an_admin_while_pending()
    {
        var batch = await Bake(_bread, 5);

        Assert.Equal(StockErrors.BatchNotYours, (await Batches.UpdateAsync(batch.Id, new(_bread, 6, null), OtherBaker)).Error);
        Assert.Equal(StockErrors.BatchNotYours, (await Batches.DeleteAsync(batch.Id, OtherBaker)).Error);
        Assert.Equal(6, (await Batches.UpdateAsync(batch.Id, new(_cake, 6, "x"), Baker)).Value.Quantity);
        Assert.True((await Batches.UpdateAsync(batch.Id, new(_bread, 7, null), Admin)).IsSuccess);

        await TakeOver(_morning);
        await Approve(batch.Id);

        Assert.Equal(StockErrors.BatchNotPending, (await Batches.UpdateAsync(batch.Id, new(_bread, 8, null), Baker)).Error);
        Assert.Equal(StockErrors.BatchNotPending, (await Batches.DeleteAsync(batch.Id, Admin)).Error);
        Assert.Equal(StockErrors.BatchNotPending, (await Approve(batch.Id)).Error);

        var other = await Bake(_bread, 1);
        Assert.True((await Batches.DeleteAsync(other.Id, Baker)).IsSuccess);
        Assert.Single(_store.BatchItems);
    }

    [Fact]
    public async Task Approval_needs_an_open_session_and_the_approvers_number_counts()
    {
        var zero = await Bake(_bread, 5);
        var agreed = await Bake(_cake, 4);

        Assert.Equal(StockErrors.NoOpenSession, (await Approve(zero.Id)).Error);

        var session = await TakeOver(_morning);

        Assert.Equal((5, 0), ((await Approve(zero.Id, 0)).Value.Quantity, _store.BatchItems[0].ApprovedQuantity));
        Assert.Equal(4, (await Approve(agreed.Id)).Value.ApprovedQuantity);

        var current = (await Sessions.GetCurrentAsync()).Session!;
        Assert.Equal((0, 4), (Line(current, _bread).Produced, Line(current, _cake).Produced));
        Assert.Equal(2, _store.SessionItems.Single().ApprovedBatchCount);

        await Close(session.Id, [new(_cake, 4, 0)]);
        Assert.Equal(StockErrors.NoOpenSession, (await Approve((await Bake(_bread, 1)).Id)).Error);
    }

    private void StopTracking(long product) => _catalog.Items.Single(p => p.Id == product).TrackStock = false;

    [Fact]
    public async Task An_untracked_product_gets_no_new_batch_but_a_waiting_one_stays_usable()
    {
        var waiting = await Bake(_bread, 5);
        var other = await Bake(_cake, 1);
        StopTracking(_bread);

        var created = await Batches.CreateAsync(new(_bread, 1, null), Baker);

        Assert.Equal(("stock.product_not_tracked", ErrorType.Validation), (created.Error.Code, created.Error.Type));
        Assert.Contains("BM", created.Error.Message);
        Assert.Equal("stock.product_not_tracked", (await Batches.UpdateAsync(other.Id, new(_bread, 1, null), Baker)).Error.Code);
        Assert.Equal(6, (await Batches.UpdateAsync(waiting.Id, new(_bread, 6, null), Baker)).Value.Quantity);

        await TakeOver(_morning);

        Assert.True((await Approve(waiting.Id)).IsSuccess);
    }

    [Fact]
    public async Task An_untracked_product_is_refused_in_counts_lines_and_waste_unless_already_in_the_session()
    {
        StopTracking(_cake);

        var first = await Sessions.TakeOverAsync(new(_morning, [new(_cake, 1)]), Seller);
        Assert.Equal("stock.product_not_tracked", first.Error.Code);

        var session = await TakeOver(_morning, (_bread, 3));

        Assert.Equal("stock.product_not_tracked", (await Close(session.Id, [new(_bread, 0, 3), new(_cake, 1, 0)])).Error.Code);
        Assert.Equal(
            "stock.product_not_tracked",
            (await Close(session.Id, [new(_bread, 0, 3)], new WasteRequest(_cake, 1, WasteReason.Other, null))).Error.Code);

        await Close(session.Id, [new(_bread, 0, 3)]);

        Assert.Equal(
            "stock.product_not_tracked",
            (await Sessions.TakeOverAsync(new(_evening, [new(_cake, 0)]), NextSeller)).Error.Code);
    }

    [Fact]
    public async Task A_product_switched_off_mid_shift_can_still_be_counted()
    {
        var session = await TakeOver(_morning, (_bread, 3));
        var batch = await Bake(_cake, 2);
        await Approve(batch.Id);
        StopTracking(_bread);
        StopTracking(_cake);

        var closed = await Close(
            session.Id,
            [new(_bread, 1, 2), new(_cake, 0, 2)],
            new WasteRequest(_cake, 1, WasteReason.Damaged, null));

        Assert.True(closed.IsSuccess);
        Assert.True((await Close(session.Id, [new(_bread, 1, 2), new(_cake, 0, 2)])).IsSuccess);

        var next = await TakeOver(_evening, (_bread, 1));

        Assert.Equal(1, Line(next, _bread).Opening);
    }

    [Fact]
    public async Task Summary_covers_locked_sessions_and_differences_name_the_three_kinds()
    {
        var first = await TakeOver(_morning, (_bread, 10));
        await Approve((await Bake(_bread, 20)).Id, 18);
        await Approve((await Bake(_cake, 3)).Id);
        await Close(first.Id, [new(_bread, 20, 7), new(_cake, 3, 0)], new WasteRequest(_bread, 1, WasteReason.Expired, null));
        var second = (await Sessions.TakeOverAsync(new(_evening, [new(_bread, 6)]), NextSeller)).Value;
        await Close(second.Id, [new(_bread, 6, 1)]);

        var summary = await Reports.GetSummaryAsync(Range);

        Assert.Equal(1, summary.SessionCount);
        Assert.Equal(["BK", "BM"], summary.Items.Select(i => i.ProductCode));
        var bread = summary.Items[1];
        Assert.Equal((18, 20, 1, -1), (bread.Produced, bread.Sold, bread.Waste, bread.Variance));

        var differences = await Reports.GetDifferencesAsync(new() { From = Range.From, To = Range.To });

        Assert.Equal(
            [
                (DifferenceType.Count, 7, 6, -1, "Lan", null),
                (DifferenceType.Batch, 20, 18, -2, "Bình", "Lan"),
                (DifferenceType.Handover, 7, 6, -1, "Lan", "Mai"),
            ],
            differences.Select(d => (d.Type, d.Entered, d.Actual, d.Difference, d.EnteredByName, d.ApprovedByName)));
        Assert.Single(await Reports.GetDifferencesAsync(new() { From = Range.From, To = Range.To, Type = DifferenceType.Batch }));
    }

    [Fact]
    public async Task Current_stock_follows_the_session()
    {
        Assert.Equal(CurrentStockBasis.None, (await Reports.GetCurrentStockAsync()).Basis);

        var session = await TakeOver(_morning, (_bread, 10));
        await Approve((await Bake(_cake, 3)).Id);
        await Bake(_cake, 100);

        var open = await Reports.GetCurrentStockAsync();
        Assert.Equal(CurrentStockBasis.Open, open.Basis);
        Assert.Equal([("BK", 3), ("BM", 10)], open.Items.Select(i => (i.ProductCode, i.Quantity)));

        _store.BatchItems.RemoveAll(b => b.Status == BatchStatus.Pending);
        await Close(session.Id, [new(_bread, 6, 4), new(_cake, 3, 0)]);

        var closed = await Reports.GetCurrentStockAsync();
        Assert.Equal((CurrentStockBasis.Closed, session.Id), (closed.Basis, closed.SessionId));
        Assert.Equal([("BM", 4)], closed.Items.Select(i => (i.ProductCode, i.Quantity)));
    }

    [Fact]
    public async Task Halves_are_kept_through_close_and_take_over()
    {
        var session = await TakeOver(_morning, (_bread, 2.500m));
        await Approve((await Bake(_bread, 0.5m)).Id, 1.5m);

        var closed = (await Close(
            session.Id, [new(_bread, 2.5m, 0.5m)], new WasteRequest(_bread, 0.5m, WasteReason.Expired, null))).Value;

        var line = Line(closed, _bread);
        Assert.Equal(
            (2.5m, 1.5m, 2.5m, 0.5m, 1m, 0.5m, -0.5m),
            (line.Opening, line.Produced, line.Sold, line.Waste, line.Expected, line.Counted, line.Variance));

        var next = await TakeOver(_evening);

        Assert.Equal(0.5m, Line(next, _bread).Opening);
        Assert.Equal(0.5m, Assert.Single((await Reports.GetCurrentStockAsync()).Items).Quantity);
        Assert.Equal(-0.5m, Assert.Single((await Reports.GetSummaryAsync(Range)).Items).Variance);
    }

    [Fact]
    public async Task Responses_carry_no_trailing_zeros()
    {
        // As read back from numeric(12,3).
        var session = await TakeOver(_morning, (_bread, 5.000m));
        var closed = (await Close(session.Id, [new(_bread, 2.500m, 2.500m)])).Value;

        var json = JsonSerializer.Serialize(Line(closed, _bread));

        Assert.Contains("\"Opening\":5,", json);
        Assert.Contains("\"Sold\":2.5,", json);
        Assert.Contains("\"Variance\":0}", json);
    }

    [Fact]
    public void Quantities_take_up_to_3_decimals()
    {
        var batch = new BatchRequestValidator();
        var approve = new ApproveBatchRequestValidator();
        var takeOver = new TakeOverRequestValidator();
        var close = new CloseSessionRequestValidator();

        foreach (var quantity in new[] { 0.5m, 2.125m, 2.5000m, 1_000_000m })
        {
            Assert.True(batch.Validate(new BatchRequest(1, quantity, null)).IsValid);
            Assert.True(approve.Validate(new ApproveBatchRequest(quantity)).IsValid);
            Assert.True(takeOver.Validate(new TakeOverRequest(1, [new(1, quantity)])).IsValid);
            Assert.True(close.Validate(new CloseSessionRequest(
                [new(1, quantity, quantity)], [new(1, quantity, WasteReason.Expired, null)])).IsValid);
        }

        foreach (var quantity in new[] { 0.1234m, 1_000_000.001m })
        {
            Assert.False(batch.Validate(new BatchRequest(1, quantity, null)).IsValid);
            Assert.False(approve.Validate(new ApproveBatchRequest(quantity)).IsValid);
            Assert.False(takeOver.Validate(new TakeOverRequest(1, [new(1, quantity)])).IsValid);
            Assert.False(close.Validate(new CloseSessionRequest([new(1, quantity, 0)], null)).IsValid);
            Assert.False(close.Validate(new CloseSessionRequest([new(1, 0, quantity)], null)).IsValid);
            Assert.False(close.Validate(new CloseSessionRequest(null, [new(1, quantity, WasteReason.Expired, null)])).IsValid);
        }

        Assert.False(batch.Validate(new BatchRequest(1, 0m, null)).IsValid);
        Assert.False(close.Validate(new CloseSessionRequest(null, [new(1, 0m, WasteReason.Expired, null)])).IsValid);
    }

    [Fact]
    public void Requests_are_validated()
    {
        var close = new CloseSessionRequestValidator();

        Assert.True(close.Validate(new CloseSessionRequest(null, null)).IsValid);
        Assert.False(close.Validate(new CloseSessionRequest([new(1, 0, 1), new(1, 0, 1)], null)).IsValid);
        Assert.False(close.Validate(new CloseSessionRequest([new(1, -1, 0)], null)).IsValid);
        Assert.False(close.Validate(new CloseSessionRequest([new(1, 0, -1)], null)).IsValid);
        Assert.False(close.Validate(new CloseSessionRequest(null, [new(1, 0, WasteReason.Expired, null)])).IsValid);
        Assert.False(close.Validate(new CloseSessionRequest(null, [new(1, 1, 0, null)])).IsValid);
        Assert.False(new TakeOverRequestValidator().Validate(new TakeOverRequest(1, [new(1, 1), new(1, 2)])).IsValid);
        Assert.False(new BatchRequestValidator().Validate(new BatchRequest(1, 0, null)).IsValid);
        Assert.True(new ApproveBatchRequestValidator().Validate(new ApproveBatchRequest(0)).IsValid);
        Assert.False(new ApproveBatchRequestValidator().Validate(new ApproveBatchRequest(-1)).IsValid);

        var range = new DateRangeQueryValidator();
        Assert.True(range.Validate(new DateRangeQuery { From = new(2026, 1, 1), To = new(2027, 1, 1) }).IsValid);
        Assert.False(range.Validate(new DateRangeQuery { From = new(2026, 1, 1), To = new(2027, 1, 2) }).IsValid);
        Assert.False(range.Validate(new DateRangeQuery { From = new(2026, 1, 2), To = new(2026, 1, 1) }).IsValid);
        Assert.False(range.Validate(new DateRangeQuery()).IsValid);
    }

    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow { get; init; }
    }
}

/// <summary>
/// Sessions and batches in memory. Ids are assigned on save, and a save that would leave two unlocked sessions is
/// refused, as the database index does.
/// </summary>
internal sealed class FakeWorkflow : IShiftSessionRepository, IBatchRepository, IUnitOfWork, IClock
{
    private long _nextId = 1;

    public DateTime UtcNow { get; set; } = new(2026, 3, 1, 1, 0, 0, DateTimeKind.Utc);

    public List<ShiftSession> SessionItems { get; } = [];

    public List<Batch> BatchItems { get; } = [];

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Assert.True(SessionItems.Count(s => s.Status != ShiftSessionStatus.Locked) <= 1);

        foreach (var session in SessionItems)
        {
            session.Id = session.Id == 0 ? _nextId++ : session.Id;

            foreach (var line in session.Lines)
            {
                line.Id = line.Id == 0 ? _nextId++ : line.Id;
                line.SessionId = session.Id;
            }

            foreach (var entry in session.Waste)
            {
                entry.Id = entry.Id == 0 ? _nextId++ : entry.Id;
            }
        }

        foreach (var batch in BatchItems.Where(b => b.Id == 0))
        {
            batch.Id = _nextId++;
            batch.CreatedAt = UtcNow;
        }

        return Task.FromResult(1);
    }

    public Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken = default) =>
        work();

    public Task<ShiftSession?> GetUnlockedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SessionItems.SingleOrDefault(s => s.Status != ShiftSessionStatus.Locked));

    Task<ShiftSession?> IShiftSessionRepository.GetByIdAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(SessionItems.FirstOrDefault(s => s.Id == id));

    public Task<bool> ExistsAsync(DateOnly businessDate, long shiftId, CancellationToken cancellationToken = default) =>
        Task.FromResult(SessionItems.Any(s => s.BusinessDate == businessDate && s.ShiftId == shiftId));

    public Task<PagedResult<ShiftSession>> ListAsync(DateOnly from, DateOnly to, PagedRequest paging, CancellationToken cancellationToken = default) =>
        Task.FromResult(PagedResult<ShiftSession>.Create(SessionItems, paging.Page, paging.PageSize, SessionItems.Count));

    public Task<IReadOnlyList<ShiftSession>> ListLockedAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ShiftSession>>(SessionItems
            .Where(s => s.Status == ShiftSessionStatus.Locked && s.BusinessDate >= from && s.BusinessDate <= to)
            .ToList());

    public void Add(ShiftSession session) => SessionItems.Add(session);

    public void RemoveLine(ShiftSession session, ShiftSessionLine line) => session.Lines.Remove(line);

    public void RemoveWaste(ShiftSession session, WasteEntry entry) => session.Waste.Remove(entry);

    public Task<PagedResult<Batch>> ListAsync(BatchStatus? status, long? enteredByUserId, PagedRequest paging, CancellationToken cancellationToken = default) =>
        Task.FromResult(PagedResult<Batch>.Create(BatchItems, paging.Page, paging.PageSize, BatchItems.Count));

    Task<Batch?> IBatchRepository.GetByIdAsync(long id, CancellationToken cancellationToken) =>
        Task.FromResult(BatchItems.FirstOrDefault(b => b.Id == id));

    public Task<bool> AnyPendingAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(BatchItems.Any(b => b.Status == BatchStatus.Pending));

    public Task<IReadOnlyList<Batch>> ListBySessionAsync(long sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Batch>>(BatchItems.Where(b => b.SessionId == sessionId).ToList());

    public Task<IReadOnlyList<Batch>> ListApprovedAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        foreach (var batch in BatchItems)
        {
            batch.Session = SessionItems.FirstOrDefault(s => s.Id == batch.SessionId);
        }

        return Task.FromResult<IReadOnlyList<Batch>>(BatchItems
            .Where(b => b.Session is { } s && s.BusinessDate >= from && s.BusinessDate <= to)
            .ToList());
    }

    public void Add(Batch batch) => BatchItems.Add(batch);

    public void Remove(Batch batch) => BatchItems.Remove(batch);
}
