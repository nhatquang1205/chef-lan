using ChefLan.Admin.Bff.Session;

namespace ChefLan.Admin.Bff.Tests;

public sealed class TokenRefresherTests
{
    private const string Session = "s";

    private static readonly ClientContext Client = new("203.0.113.1", "https", "test");

    private readonly FakeClock _clock = new();
    private readonly FakeStaffAuthApi _api;
    private readonly TokenRefresher _refresher;

    public TokenRefresherTests()
    {
        _api = new FakeStaffAuthApi(_clock);
        _refresher = Refreshers.Create(_api, _clock);
    }

    private TokenSet Tokens(TimeSpan expiresIn) =>
        new("a0", _clock.GetUtcNow() + expiresIn, "r0", _clock.GetUtcNow() + TimeSpan.FromHours(24));

    private Task<RefreshOutcome> Ensure(TokenSet tokens) => _refresher.EnsureFreshAsync(Session, tokens, Client);

    private async Task<RefreshOutcome> EnsureAndRelease(TokenSet tokens)
    {
        var outcome = await Ensure(tokens);

        if (outcome.Pin is not null)
        {
            _refresher.Release(outcome.Pin);
        }

        return outcome;
    }

    [Fact]
    public async Task A_fresh_token_is_not_refreshed()
    {
        var tokens = Tokens(TimeSpan.FromMinutes(10));

        var outcome = await Ensure(tokens);

        Assert.Equal(tokens, outcome.Tokens);
        Assert.Empty(_api.Presented);
    }

    [Fact]
    public async Task A_token_close_to_expiry_is_refreshed_once()
    {
        var outcome = await Ensure(Tokens(TimeSpan.FromSeconds(59)));

        Assert.Equal("r1", outcome.Tokens.RefreshToken);
        Assert.Equal(_clock.GetUtcNow() + TimeSpan.FromHours(24), outcome.Tokens.SessionExpiresAt);
        Assert.Equal(["r0"], _api.Presented);
    }

    [Theory]
    [InlineData(15 * 60)]
    [InlineData(60)] // access tokens living no longer than the refresh skew
    public async Task Concurrent_callers_cause_one_refresh_and_get_the_same_set(int lifetimeSeconds)
    {
        _api.AccessLifetime = TimeSpan.FromSeconds(lifetimeSeconds);
        _api.Gate = new TaskCompletionSource();
        var tokens = Tokens(TimeSpan.FromSeconds(-1));

        var calls = Enumerable.Range(0, 10).Select(_ => Ensure(tokens)).ToArray();
        _api.Gate.SetResult();
        var outcomes = await Task.WhenAll(calls);
        var late = await Ensure(tokens);

        Assert.All(outcomes.Append(late), o => Assert.Equal("r1", o.Tokens.RefreshToken));
        Assert.Single(outcomes, o => o.Pin is not null);
        Assert.Equal(["r0"], _api.Presented);
    }

    [Fact]
    public async Task A_rotated_token_reuses_the_new_set_for_two_minutes()
    {
        var tokens = Tokens(TimeSpan.Zero);
        await EnsureAndRelease(tokens);

        _clock.Advance(TimeSpan.FromSeconds(119));
        var outcome = await Ensure(tokens);

        Assert.Equal("r1", outcome.Tokens.RefreshToken);
        Assert.Equal(["r0"], _api.Presented);

        // Past the window the BFF has forgotten: the API decides (and would call it a replay).
        _clock.Advance(TimeSpan.FromSeconds(2));
        await Ensure(tokens);
        Assert.Equal(["r0", "r0"], _api.Presented);
    }

    [Fact]
    public async Task A_token_rotated_twice_leads_to_the_latest_and_never_presents_a_used_one()
    {
        _api.AccessLifetime = TimeSpan.FromSeconds(30);
        var first = await EnsureAndRelease(Tokens(TimeSpan.Zero));
        await EnsureAndRelease(first.Tokens);

        var outcome = await Ensure(Tokens(TimeSpan.Zero));

        Assert.Equal("r2", outcome.Tokens.RefreshToken);
        Assert.Equal(["r0", "r1"], _api.Presented);
        Assert.False(_refresher.IsCurrent(Session, first.Tokens));
        Assert.True(_refresher.IsCurrent(Session, outcome.Tokens));
    }

    [Fact]
    public async Task A_rotation_is_kept_while_the_request_that_did_it_is_still_running()
    {
        var tokens = Tokens(TimeSpan.Zero);
        var upload = await Ensure(tokens);

        _clock.Advance(TimeSpan.FromMinutes(10));
        var meanwhile = await Ensure(tokens);

        Assert.Equal("r1", meanwhile.Tokens.RefreshToken);
        Assert.Equal(["r0"], _api.Presented);

        _refresher.Release(upload.Pin!);
        _clock.Advance(TimeSpan.FromMinutes(3));
        await Ensure(tokens);
        Assert.Equal(["r0", "r0"], _api.Presented);
    }

    [Fact]
    public async Task A_caller_that_gives_up_does_not_cancel_the_refresh()
    {
        _api.Gate = new TaskCompletionSource();
        var tokens = Tokens(TimeSpan.Zero);
        using var abort = new CancellationTokenSource();

        var aborted = _refresher.EnsureFreshAsync(Session, tokens, Client, abort.Token);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => aborted);

        var next = Ensure(tokens);
        _api.Gate.SetResult();

        Assert.Equal("r1", (await next).Tokens.RefreshToken);
        Assert.Equal(["r0"], _api.Presented);
    }

    [Fact]
    public async Task A_refused_refresh_means_the_session_expired()
    {
        _api.Failure = new RefreshReply(RefreshStatus.Rejected);
        var tokens = Tokens(TimeSpan.Zero);

        Assert.Equal(RefreshStatus.Rejected, (await Ensure(tokens)).Status);
        Assert.Equal(RefreshStatus.Rejected, (await Ensure(tokens)).Status);
        Assert.Single(_api.Presented);
    }

    [Fact]
    public async Task A_failed_refresh_is_tried_again()
    {
        _api.Failure = new RefreshReply(RefreshStatus.Failed, StatusCode: 429);
        var tokens = Tokens(TimeSpan.Zero);

        var failed = await Ensure(tokens);
        _api.Failure = null;
        var retried = await Ensure(tokens);

        Assert.Equal(RefreshStatus.Failed, failed.Status);
        Assert.Equal(tokens, failed.Tokens);
        Assert.Equal(RefreshStatus.Ok, retried.Status);
    }

    [Fact]
    public async Task An_ended_session_is_never_current()
    {
        var outcome = await Ensure(Tokens(TimeSpan.Zero));

        _refresher.End(Session);

        Assert.True(_refresher.IsEnded(Session));
        Assert.False(_refresher.IsCurrent(Session, outcome.Tokens));
    }
}
