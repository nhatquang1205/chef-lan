using ChefLan.Admin.Bff.Session;
using Microsoft.Extensions.Options;

namespace ChefLan.Admin.Bff.Tests;

internal sealed class FakeClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Hands out r1, r2, ... Set <see cref="Gate"/> to hold calls in flight.</summary>
internal sealed class FakeStaffAuthApi(TimeProvider clock) : IStaffAuthApi
{
    public List<string> Presented { get; } = [];

    public TimeSpan AccessLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public RefreshReply? Failure { get; set; }

    public TaskCompletionSource? Gate { get; set; }

    public async Task<RefreshReply> RefreshAsync(string refreshToken, ClientContext client)
    {
        Presented.Add(refreshToken);
        var number = Presented.Count;

        if (Gate is not null)
        {
            await Gate.Task;
        }

        return Failure ?? new RefreshReply(
            RefreshStatus.Ok, $"a{number}", clock.GetUtcNow() + AccessLifetime, $"r{number}");
    }
}

internal static class Refreshers
{
    public static TokenRefresher Create(IStaffAuthApi api, TimeProvider clock) =>
        new(api, clock, Options.Create(new BffOptions()));
}
