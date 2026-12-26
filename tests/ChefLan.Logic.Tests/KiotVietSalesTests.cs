using System.Globalization;
using System.Text.Json;
using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Queries;
using ChefLan.Logic.Stock.Services;
using ChefLan.Logic.Stock.Validators;
using Microsoft.Extensions.Logging;

namespace ChefLan.Logic.Tests;

public sealed class KiotVietSalesTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    private readonly FakeKiotViet _kiotViet = new();
    private readonly FakeKiotVietStore _store = new();
    private readonly KiotVietClock _clock = new() { UtcNow = At(10, 0) };
    private readonly KiotVietSession _session = new();
    private readonly ListLogger<KiotVietSalesSync> _log = new();

    private KiotVietSalesSync Sync => new(_kiotViet, _store, _store, _clock, _session, _log);

    /// <summary>A time of the shop on 2026-12-25, in UTC.</summary>
    private static DateTime At(int hour, int minute) =>
        new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc).AddHours(hour - 7).AddMinutes(minute);

    private Task Run() => Sync.RunOnceAsync();

    private decimal Daily(string code, DateOnly? date = null) =>
        _store.Sum(i => i.BusinessDate == (date ?? Today)).SingleOrDefault(l => l.KiotVietCode == code)?.Quantity ?? 0;

    private decimal InSession(long session, string code) =>
        _store.Sum(i => i.SessionId == session).SingleOrDefault(l => l.KiotVietCode == code)?.Quantity ?? 0;

    /// <summary>An invoice already counted, with these lines.</summary>
    private void Sold(long id, DateTime at, params (string Code, string Name, decimal Quantity)[] lines)
    {
        _store.Counted[id] = new KiotVietCountedInvoice
        {
            InvoiceId = id, PurchasedAt = at, BusinessDate = DateOnly.FromDateTime(at.AddHours(7)), LinesStored = true,
        };

        foreach (var (code, name, quantity) in lines)
        {
            _store.Lines[(id, code)] = new KiotVietSoldLine(code, name, quantity);
        }
    }

    private void OpenSession(long id, DateTime openedAt, DateTime? closedAt = null) =>
        _store.Sessions.Add(new ShiftSession { Id = id, OpenedAt = openedAt, ClosedAt = closedAt });

    [Fact]
    public async Task Counts_a_new_invoice_into_the_day_and_the_session_running_at_the_sale()
    {
        OpenSession(1, At(6, 0), At(9, 0));
        OpenSession(2, At(9, 0));
        _kiotViet.Add(11, At(8, 0), ("sp000006 ", 2), ("B194", 1));

        await Run();

        Assert.Equal(2, Daily("SP000006"));
        Assert.Equal(1, Daily("B194"));
        Assert.Equal(2, InSession(1, "SP000006"));
        Assert.Equal(0, InSession(2, "SP000006"));
        var row = _store.Counted[11];
        Assert.Equal((Today, 1L, At(8, 0)), (row.BusinessDate, row.SessionId, row.PurchasedAt));
        Assert.Equal(_clock.UtcNow, _store.State!.LastSuccessAt);
    }

    [Fact]
    public async Task An_invoice_is_counted_only_once()
    {
        OpenSession(1, At(6, 0));
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));

        await Run();
        await Run();

        Assert.Equal(2, Daily("SP000006"));
        Assert.Equal(2, InSession(1, "SP000006"));
        Assert.Equal(1, _kiotViet.DetailCalls);
        Assert.Equal(1, _kiotViet.Logins);
    }

    [Fact]
    public async Task Lines_of_one_code_are_summed_exactly()
    {
        OpenSession(1, At(6, 0));
        _kiotViet.Add(11, At(8, 0), ("SP000006", 1), ("sp000006", 0.5m), ("SP000015", 0.5m), ("SP000015", 0.5m), ("", 1));

        await Run();

        Assert.Equal(1.5m, Daily("SP000006"));
        Assert.Equal(1m, Daily("SP000015"));
        Assert.Equal(1.5m, InSession(1, "SP000006"));
        Assert.Equal(2, _store.Lines.Count);
        Assert.Equal(1.5m, _store.Lines[(11, "SP000006")].Quantity);
        Assert.True(_store.Counted[11].LinesStored);
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("rounded"));
    }

    [Fact]
    public async Task A_quantity_with_more_than_3_decimals_is_rounded_with_a_warning()
    {
        _kiotViet.Add(11, At(8, 0), ("CF", 0.1235m), ("TINY", 0.0004m));

        await Run();

        Assert.Equal(0.124m, Daily("CF"));
        Assert.Equal("CF", Assert.Single(_store.Lines).Value.KiotVietCode);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("rounded"));
        Assert.DoesNotContain(_log.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task A_cancelled_half_drops_out_as_a_half()
    {
        OpenSession(1, At(6, 0));
        _kiotViet.Add(11, At(8, 0), ("SP000015", 0.5m));
        _kiotViet.Add(12, At(8, 30), ("SP000015", 2));
        await Run();

        _kiotViet.Cancel(11);
        await Run();

        Assert.Equal(2m, Daily("SP000015"));
        Assert.Equal(2m, InSession(1, "SP000015"));
    }

    [Fact]
    public async Task Without_a_running_session_only_the_day_counts()
    {
        OpenSession(1, At(9, 0));
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));

        await Run();

        Assert.Equal(2, Daily("SP000006"));
        Assert.Equal(0, InSession(1, "SP000006"));
        Assert.Null(_store.Counted[11].SessionId);
    }

    [Theory]
    [InlineData(0, 29, "2026-12-24")]
    [InlineData(0, 30, "2026-12-25")]
    public async Task The_previous_day_is_included_for_half_an_hour_after_midnight(int hour, int minute, string from)
    {
        _clock.UtcNow = At(hour, minute);

        await Run();

        Assert.Equal(
            (DateOnly.Parse(from, CultureInfo.InvariantCulture), Today.AddDays(1)),
            _kiotViet.Windows[1]);
    }

    [Theory]
    [InlineData(-1, "2026-12-24")]
    [InlineData(-3, "2026-12-22")]
    [InlineData(-10, "2026-12-22")]
    public async Task After_an_outage_sales_are_caught_up_from_the_last_good_poll_at_most_three_days_back(
        int lastSuccessDays,
        string from)
    {
        _clock.UtcNow = At(10, 0).AddDays(lastSuccessDays);
        await Run();
        _clock.UtcNow = At(10, 0);

        await Run();

        Assert.Equal(
            (DateOnly.Parse(from, CultureInfo.InvariantCulture), Today.AddDays(1)),
            _kiotViet.Windows[1]);
    }

    [Fact]
    public async Task Cancellations_are_looked_for_over_the_last_three_days()
    {
        _clock.UtcNow = At(10, 0);

        await Run();

        Assert.Equal((Today.AddDays(-3), Today.AddDays(1)), _kiotViet.Windows[2]);
    }

    [Fact]
    public async Task A_sale_before_midnight_counts_on_its_own_day()
    {
        _clock.UtcNow = At(0, 10);
        _kiotViet.Add(11, At(0, -5), ("SP000006", 2));

        await Run();

        Assert.Equal(2, Daily("SP000006", Today.AddDays(-1)));
        Assert.Equal(0, Daily("SP000006"));
    }

    [Fact]
    public async Task An_invoice_whose_detail_is_not_completed_is_skipped()
    {
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));
        _kiotViet.Invoices[11].DetailStatus = 3;

        await Run();

        Assert.Empty(_store.Counted);
        Assert.Empty(_store.Lines);
        Assert.Null(_store.State!.FailingSince);
    }

    [Fact]
    public async Task A_cancellation_marks_the_invoice_once_keeps_its_lines_and_leaves_the_sums()
    {
        OpenSession(1, At(6, 0), At(9, 0));
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));
        _kiotViet.Add(12, At(8, 30), ("SP000006", 5));
        await Run();

        OpenSession(2, At(9, 0));
        _kiotViet.Cancel(11);
        var cancelledAt = _clock.UtcNow;
        await Run();
        _clock.UtcNow = At(10, 5);
        await Run();

        Assert.Equal(5, Daily("SP000006"));
        Assert.Equal(5, InSession(1, "SP000006"));
        Assert.Equal(0, InSession(2, "SP000006"));
        Assert.Equal(cancelledAt, _store.Counted[11].CancelledAt);
        Assert.Equal(2, _store.Lines[(11, "SP000006")].Quantity);
        var sold = await _store.SumSoldAsync(At(0, 0), At(23, 0));
        Assert.Equal(5, Assert.Single(sold).Quantity);
    }

    [Fact]
    public async Task An_invoice_listed_as_cancelled_is_not_marked_unless_its_detail_says_so()
    {
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));
        await Run();

        _kiotViet.Invoices[11].ListStatus = 2;
        await Run();

        Assert.Null(_store.Counted[11].CancelledAt);
    }

    [Fact]
    public async Task Invoices_without_lines_get_them_oldest_first_at_most_50_a_run()
    {
        for (var id = 1; id <= 60; id++)
        {
            var at = At(8, 0).AddMinutes(id);
            _kiotViet.Add(id, at, ("A", 1));
            _store.Counted[id] = new KiotVietCountedInvoice { InvoiceId = id, PurchasedAt = at, BusinessDate = Today };
        }

        await Run();

        Assert.Equal(50, _kiotViet.DetailCalls);
        Assert.Equal(50, Daily("A"));
        Assert.Equal(Enumerable.Range(51, 10), _store.Counted.Values.Where(i => !i.LinesStored).Select(i => (int)i.InvoiceId).Order());

        await Run();

        Assert.Equal(60, _kiotViet.DetailCalls);
        Assert.Equal(60, Daily("A"));

        await Run();

        Assert.Equal(60, _kiotViet.DetailCalls);
    }

    [Fact]
    public async Task A_cancelled_invoice_without_lines_is_marked_without_a_call()
    {
        _store.Counted[11] = new KiotVietCountedInvoice { InvoiceId = 11, PurchasedAt = At(8, 0), CancelledAt = At(9, 0) };

        await Run();

        Assert.True(_store.Counted[11].LinesStored);
        Assert.Equal(0, _kiotViet.DetailCalls);
        Assert.Empty(_store.Lines);
    }

    [Fact]
    public async Task A_failure_while_filling_in_lines_is_recorded_and_retried()
    {
        _kiotViet.Add(11, At(8, 0), ("A", 1));
        _store.Counted[11] = new KiotVietCountedInvoice { InvoiceId = 11, PurchasedAt = At(8, 0), BusinessDate = Today };
        _kiotViet.FailingDetail = 11;

        await Run();

        Assert.False(_store.Counted[11].LinesStored);
        Assert.NotNull(_store.State!.FailingSince);

        _kiotViet.FailingDetail = null;
        await Run();

        Assert.True(_store.Counted[11].LinesStored);
        Assert.Equal(1, Daily("A"));
    }

    [Fact]
    public async Task An_invoice_cancelled_before_it_was_counted_changes_nothing()
    {
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));
        _kiotViet.Cancel(11);

        await Run();

        Assert.Empty(_store.Counted);
        Assert.Empty(_store.Lines);
        Assert.Equal(0, _kiotViet.DetailCalls);
    }

    [Fact]
    public async Task All_pages_are_read()
    {
        _kiotViet.PageSize = 1;
        _kiotViet.Add(11, At(8, 0), ("A", 1));
        _kiotViet.Add(12, At(8, 1), ("A", 1));
        _kiotViet.Add(13, At(8, 2), ("A", 1));

        await Run();

        Assert.Equal(3, Daily("A"));
    }

    [Fact]
    public async Task An_expired_token_signs_in_once_more_and_retries_the_call()
    {
        _session.Token = "stale";
        _kiotViet.Add(11, At(8, 0), ("SP000006", 2));

        await Run();

        Assert.Equal(1, _kiotViet.Logins);
        Assert.Equal(2, Daily("SP000006"));
        Assert.Null(_store.State!.FailingSince);
    }

    [Fact]
    public async Task A_refused_login_is_tried_once_and_recorded()
    {
        _kiotViet.LoginReply = new(401, "{}");

        await Run();

        Assert.Equal(1, _kiotViet.Logins);
        Assert.Equal(0, _kiotViet.ListCalls);
        Assert.Equal(_clock.UtcNow, _store.State!.FailingSince);
        Assert.Equal("Login refused (status 401).", _store.State.LastError);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_call_refused_after_a_new_sign_in_fails_without_a_loop()
    {
        _kiotViet.ListStatusCode = 403;

        await Run();

        Assert.Equal(1, _kiotViet.Logins);
        Assert.Equal(1, _kiotViet.ListCalls);
        Assert.NotNull(_store.State!.FailingSince);
    }

    [Fact]
    public async Task A_failure_halfway_keeps_what_was_counted()
    {
        _kiotViet.Add(11, At(8, 0), ("A", 1));
        _kiotViet.Add(12, At(8, 1), ("A", 1));
        _kiotViet.FailingDetail = 12;

        await Run();

        Assert.Equal(1, Daily("A"));
        Assert.NotNull(_store.State!.FailingSince);

        _kiotViet.FailingDetail = null;
        await Run();

        Assert.Equal(2, Daily("A"));
    }

    [Fact]
    public async Task An_exception_is_recorded_not_thrown()
    {
        _kiotViet.Throw = new InvalidOperationException("boom");

        await Run();

        Assert.Equal("Unexpected InvalidOperationException.", _store.State!.LastError);
    }

    [Fact]
    public async Task Error_is_logged_once_after_30_minutes_and_recovery_is_logged()
    {
        _kiotViet.ListStatusCode = 500;
        int Errors() => _log.Entries.Count(e => e.Level == LogLevel.Error);

        for (var minute = 0; minute <= 25; minute += 5)
        {
            _clock.UtcNow = At(10, minute);
            await Run();
        }

        Assert.Equal(0, Errors());

        for (var minute = 30; minute <= 50; minute += 5)
        {
            _clock.UtcNow = At(10, minute);
            await Run();
        }

        Assert.Equal(1, Errors());
        Assert.Equal(At(10, 0), _store.State!.FailingSince);

        _kiotViet.ListStatusCode = 200;
        await Run();

        Assert.Null(_store.State.FailingSince);
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Information && e.Message.Contains("recovered"));

        // A new run of failures is reported again.
        _kiotViet.ListStatusCode = 500;
        await Run();
        _clock.UtcNow = At(11, 30);
        await Run();

        Assert.Equal(2, Errors());
    }

    /// <summary>A service over a catalog of one product, code SP1, in category 1.</summary>
    private async Task<KiotVietSalesService> ServiceAsync()
    {
        var catalog = new FakeStock();
        catalog.Add(new Product
        {
            Code = "SP1", KiotVietCode = "SP1", Name = "Sourdough", Unit = "cái", CategoryId = 1,
            Category = new ProductCategory { Name = "Bánh mì" },
        });
        await catalog.SaveChangesAsync();

        return new KiotVietSalesService(_store, catalog, new FakeWorkflow(), new Settings(true), _clock);
    }

    [Fact]
    public async Task Sales_are_totalled_named_searched_without_accents_and_sorted()
    {
        var service = await ServiceAsync();
        Sold(1, At(8, 0).AddDays(-1), ("SP1", "Bánh cũ", 2), ("SP2", "Bánh bao cũ", 1));
        Sold(2, At(8, 0), ("SP1", "Bánh đậu", 3), ("SP2", "Bánh bao", 8));

        var all = await service.GetSalesAsync(new() { From = Today.AddDays(-1) });
        Assert.Equal(["SP2", "SP1"], all.Items.Select(i => i.KiotVietCode));
        Assert.Equal(14, all.TotalQuantity);
        Assert.Equal(("Bánh đậu", 5, "Bánh mì"), (all.Items[1].Name, all.Items[1].Quantity, all.Items[1].CategoryName));
        Assert.Equal("Bánh bao", all.Items[0].Name);
        Assert.NotNull(all.Items[1].ProductId);
        Assert.Null(all.Items[0].ProductId);

        var found = await service.GetSalesAsync(new() { From = Today.AddDays(-1), Q = "BANH BAO" });
        Assert.Equal(("SP2", 9), (Assert.Single(found.Items).KiotVietCode, found.TotalQuantity));
        Assert.Equal("SP1", Assert.Single((await service.GetSalesAsync(new() { Q = "banh dau" })).Items).KiotVietCode);
        Assert.Empty((await service.GetSalesAsync(new() { Q = "sourd" })).Items);
        Assert.Empty((await service.GetSalesAsync(new() { Q = "%" })).Items);

        var today = await service.GetSalesAsync(new());
        Assert.Equal(11, today.TotalQuantity);
        Assert.True(today.Sync.Enabled);
        Assert.False(today.Sync.Failing);
    }

    [Fact]
    public async Task A_time_span_includes_its_start_and_excludes_its_end()
    {
        var service = await ServiceAsync();
        Sold(1, At(5, 59), ("A", "A", 1));
        Sold(2, At(6, 0), ("A", "A", 2));
        Sold(3, At(20, 59).AddDays(1), ("A", "A", 4));
        Sold(4, At(21, 0).AddDays(1), ("A", "A", 8));

        var span = await service.GetSalesAsync(new()
        {
            From = Today, FromTime = new TimeOnly(6, 0), To = Today.AddDays(1), ToTime = new TimeOnly(21, 0),
        });
        var wholeDays = await service.GetSalesAsync(new() { From = Today, To = Today.AddDays(1) });

        Assert.Equal(6, span.TotalQuantity);
        Assert.Equal(15, wholeDays.TotalQuantity);
    }

    [Fact]
    public async Task Sales_are_filtered_by_category_or_by_not_being_in_the_catalog()
    {
        var service = await ServiceAsync();
        Sold(1, At(8, 0), ("SP1", "x", 3), ("SP2", "Bánh bao", 9));

        var category = await service.GetSalesAsync(new() { CategoryId = 1 });
        var other = await service.GetSalesAsync(new() { CategoryId = 2 });
        var uncategorized = await service.GetSalesAsync(new() { Uncategorized = true });

        Assert.Equal(("SP1", 3), (Assert.Single(category.Items).KiotVietCode, category.TotalQuantity));
        Assert.Empty(other.Items);
        Assert.Equal(("SP2", 9), (Assert.Single(uncategorized.Items).KiotVietCode, uncategorized.TotalQuantity));
    }

    [Theory]
    [InlineData("06:00", "21:00", 0, null, null, true)]
    [InlineData("21:00", "06:00", 1, null, null, true)]
    [InlineData("21:00", "06:00", 0, null, null, false)]
    [InlineData("06:00", "06:00", 0, null, null, false)]
    [InlineData(null, "00:00", 0, null, null, false)]
    [InlineData("23:59", null, 0, null, null, true)]
    [InlineData(null, null, 0, 1L, false, true)]
    [InlineData(null, null, 0, null, true, true)]
    [InlineData(null, null, 0, 1L, true, false)]
    public void The_span_and_the_category_filters_are_validated(
        string? fromTime,
        string? toTime,
        int days,
        long? categoryId,
        bool? uncategorized,
        bool valid)
    {
        static TimeOnly? Time(string? text) =>
            text is null ? null : TimeOnly.Parse(text, CultureInfo.InvariantCulture);

        var result = new KiotVietSalesQueryValidator(_clock).Validate(new KiotVietSalesQuery
        {
            To = Today.AddDays(days), FromTime = Time(fromTime), ToTime = Time(toTime),
            CategoryId = categoryId, Uncategorized = uncategorized,
        });

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public async Task Session_sales_of_an_unknown_session_are_not_found()
    {
        var service = new KiotVietSalesService(_store, new FakeStock(), new FakeWorkflow(), new Settings(false), _clock);

        var result = await service.GetSessionSalesAsync(5);

        Assert.Equal("stock.session_not_found", result.Error.Code);
        Assert.False((await service.GetStatusAsync()).Sync.Enabled);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("2025-12-25", "2026-12-25", true)]
    [InlineData("2025-12-24", "2026-12-25", false)]
    [InlineData("2026-12-26", null, false)]
    [InlineData("2026-12-25", "2026-12-24", false)]
    public void The_range_is_validated_with_today_as_the_default(string? from, string? to, bool valid)
    {
        static DateOnly? Date(string? text) =>
            text is null ? null : DateOnly.Parse(text, CultureInfo.InvariantCulture);

        var result = new KiotVietSalesQueryValidator(_clock).Validate(new KiotVietSalesQuery { From = Date(from), To = Date(to) });

        Assert.Equal(valid, result.IsValid);
    }

    private sealed record Settings(bool SyncEnabled) : IKiotVietSettings;
}

internal sealed class KiotVietClock : ChefLan.Commons.Time.IClock
{
    public DateTime UtcNow { get; set; }
}

internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
}

/// <summary>Answers with the same JSON shape as the fixtures. The token "stale" is refused.</summary>
internal sealed class FakeKiotViet : IKiotVietClient
{
    public sealed class Invoice
    {
        public DateTime PurchasedAt { get; init; }

        public int ListStatus { get; set; } = 1;

        public int DetailStatus { get; set; } = 1;

        public (string Code, decimal Quantity)[] Lines { get; set; } = [];
    }

    public Dictionary<long, Invoice> Invoices { get; } = [];

    public KiotVietReply LoginReply { get; set; } = new(200, KiotVietParserTests.Fixture("login.json"));

    public int ListStatusCode { get; set; } = 200;

    public long? FailingDetail { get; set; }

    public Exception? Throw { get; set; }

    public int PageSize { get; set; } = 100;

    public int Logins { get; private set; }

    public int ListCalls { get; private set; }

    public int DetailCalls { get; private set; }

    public Dictionary<int, (DateOnly From, DateOnly To)> Windows { get; } = [];

    public void Add(long id, DateTime purchasedAt, params (string Code, decimal Quantity)[] lines) =>
        Invoices[id] = new Invoice { PurchasedAt = purchasedAt, Lines = lines };

    public void Cancel(long id) => (Invoices[id].ListStatus, Invoices[id].DetailStatus) = (2, 2);

    public Task<Result<KiotVietReply>> LoginAsync(CancellationToken cancellationToken = default)
    {
        Logins++;
        return Reply(LoginReply.StatusCode, LoginReply.Body);
    }

    public Task<Result<KiotVietReply>> ListInvoicesAsync(
        string token,
        DateOnly from,
        DateOnly to,
        int status,
        int page,
        CancellationToken cancellationToken = default)
    {
        ListCalls++;
        Windows[status] = (from, to);

        if (Throw is not null)
        {
            throw Throw;
        }

        if (token == "stale")
        {
            return Reply(401, "");
        }

        var matching = Invoices.Where(i => i.Value.ListStatus == status).ToList();

        return Reply(ListStatusCode, JsonSerializer.Serialize(new
        {
            data = new
            {
                items = matching.Skip((page - 1) * PageSize).Take(PageSize).Select(i => new { id = i.Key, status }),
                total_pages = (matching.Count + PageSize - 1) / PageSize,
            },
        }));
    }

    public Task<Result<KiotVietReply>> GetInvoiceAsync(string token, long invoiceId, CancellationToken cancellationToken = default)
    {
        DetailCalls++;

        if (invoiceId == FailingDetail)
        {
            return Reply(500, "");
        }

        var invoice = Invoices[invoiceId];

        return Reply(200, JsonSerializer.Serialize(new
        {
            Id = invoiceId,
            Status = invoice.DetailStatus,
            PurchaseDate = new DateTimeOffset(invoice.PurchasedAt).ToOffset(TimeSpan.FromHours(7)),
            InvoiceDetails = invoice.Lines.Select(l => new { ProductCode = l.Code, ProductName = l.Code, l.Quantity }),
        }));
    }

    private static Task<Result<KiotVietReply>> Reply(int status, string body) =>
        Task.FromResult<Result<KiotVietReply>>(new KiotVietReply(status, body));
}

internal sealed class FakeKiotVietStore : IKiotVietSalesRepository, IUnitOfWork
{
    public List<ShiftSession> Sessions { get; } = [];

    public Dictionary<long, KiotVietCountedInvoice> Counted { get; } = [];

    public Dictionary<(long, string), KiotVietSoldLine> Lines { get; } = [];

    public KiotVietSyncState? State { get; private set; }

    public Task<IReadOnlyList<KiotVietCountedInvoice>> ListCountedAsync(
        IReadOnlyCollection<long> invoiceIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KiotVietCountedInvoice>>(
            Counted.Values.Where(i => invoiceIds.Contains(i.InvoiceId)).ToList());

    public Task<bool> TryAddCountedAsync(KiotVietCountedInvoice invoice, CancellationToken cancellationToken = default) =>
        Task.FromResult(Counted.TryAdd(invoice.InvoiceId, invoice));

    public Task<bool> TryMarkCancelledAsync(long invoiceId, DateTime cancelledAt, CancellationToken cancellationToken = default)
    {
        if (!Counted.TryGetValue(invoiceId, out var row) || row.CancelledAt is not null)
        {
            return Task.FromResult(false);
        }

        row.CancelledAt = cancelledAt;
        return Task.FromResult(true);
    }

    public Task<long?> FindSessionIdAsync(DateTime at, CancellationToken cancellationToken = default) =>
        Task.FromResult(Sessions.AsQueryable().RunningAt(at).Select(s => (long?)s.Id).FirstOrDefault());

    public Task AddLinesAsync(long invoiceId, IReadOnlyList<KiotVietSoldLine> lines, CancellationToken cancellationToken = default)
    {
        foreach (var line in lines)
        {
            Lines.TryAdd((invoiceId, line.KiotVietCode), line);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<KiotVietCountedInvoice>> ListWithoutLinesAsync(int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KiotVietCountedInvoice>>(
            Counted.Values.Where(i => !i.LinesStored).OrderBy(i => i.PurchasedAt).Take(limit).ToList());

    public Task MarkLinesStoredAsync(long invoiceId, CancellationToken cancellationToken = default)
    {
        Counted[invoiceId].LinesStored = true;
        return Task.CompletedTask;
    }

    public List<KiotVietSoldLine> Sum(Func<KiotVietCountedInvoice, bool> where) =>
        Lines
            .Select(l => (Invoice: Counted[l.Key.Item1], Line: l.Value))
            .Where(x => x.Invoice.CancelledAt is null && where(x.Invoice))
            .GroupBy(x => x.Line.KiotVietCode)
            .Select(g => new KiotVietSoldLine(
                g.Key,
                g.OrderByDescending(x => x.Invoice.PurchasedAt).First().Line.ProductName,
                g.Sum(x => x.Line.Quantity)))
            .ToList();

    public Task<KiotVietSyncState?> GetStateAsync(CancellationToken cancellationToken = default) => Task.FromResult(State);

    public void AddState(KiotVietSyncState state) => State = state;

    public Task<IReadOnlyList<KiotVietSoldLine>> SumSoldAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KiotVietSoldLine>>(Sum(i => i.PurchasedAt >= from && i.PurchasedAt < to));

    public Task<IReadOnlyList<KiotVietSoldLine>> SumSoldInSessionAsync(long sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KiotVietSoldLine>>(Sum(i => i.SessionId == sessionId));

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken = default) => work();
}
