using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace ChefLan.Admin.Bff.Session;

/// <param name="Tokens">On success the set to use; on failure the set that could not be refreshed.</param>
/// <param name="Pin">Set only for the caller that did the refresh: pass it to <see cref="TokenRefresher.Release"/>.</param>
internal sealed record RefreshOutcome(
    RefreshStatus Status,
    TokenSet Tokens,
    int? StatusCode = null,
    string? RetryAfter = null,
    string? Pin = null);

/// <summary>
/// Refresh tokens rotate, and the API revokes every session of an account that presents a used one, so parallel
/// requests carrying the same cookie must cause exactly one refresh. Each refresh is remembered under the hash of the
/// old token: whoever arrives with it waits for, or reuses, the same result.
/// <para>All of this is in memory, which is only correct with a SINGLE BFF instance.</para>
/// </summary>
internal sealed class TokenRefresher(IStaffAuthApi api, TimeProvider clock, IOptions<BffOptions> options)
{
    public static readonly TimeSpan RotationMemory = TimeSpan.FromMinutes(2);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Rotation> _rotations = [];
    private readonly Dictionary<string, (string TokenHash, DateTimeOffset Until)> _latest = [];
    private readonly Dictionary<string, DateTimeOffset> _ended = [];

    public async Task<RefreshOutcome> EnsureFreshAsync(
        string sessionId,
        TokenSet tokens,
        ClientContext client,
        CancellationToken cancellationToken = default)
    {
        var current = tokens;
        var rotated = false;

        while (true)
        {
            string key;
            Rotation? rotation;
            var owner = false;

            lock (_gate)
            {
                var now = clock.GetUtcNow();
                Purge(now);
                key = Hash(current.RefreshToken);

                if (!_rotations.TryGetValue(key, out rotation))
                {
                    // A set taken from the memory is used until it really expires. Holding it to the skew as well
                    // would make every waiter refresh again when access tokens live no longer than the skew.
                    var margin = rotated ? TimeSpan.Zero : options.Value.RefreshSkew;

                    if (current.AccessExpiresAt - now > margin)
                    {
                        return new RefreshOutcome(RefreshStatus.Ok, current);
                    }

                    rotation = new Rotation();
                    _rotations.Add(key, rotation);
                    owner = true;
                }
                else if (rotation.Result.Task.IsCompletedSuccessfully)
                {
                    var done = rotation.Result.Task.Result;

                    if (done.Status != RefreshStatus.Ok)
                    {
                        return done;
                    }

                    current = done.Tokens;
                    rotated = true;
                    continue;
                }
            }

            if (owner)
            {
                _ = RefreshAsync(sessionId, key, rotation, current, client);
            }

            try
            {
                var outcome = await rotation.Result.Task.WaitAsync(cancellationToken);
                return owner ? outcome with { Pin = key } : outcome;
            }
            catch (OperationCanceledException) when (owner)
            {
                Release(key);
                throw;
            }
        }
    }

    /// <summary>
    /// The request that did a refresh is over, so the browser has had its chance to receive the new cookie. Until then
    /// the rotation is kept however long it takes: the new cookie only travels with the response, and a video upload
    /// answers many minutes later while other requests still carry the old token.
    /// </summary>
    public void Release(string pin)
    {
        lock (_gate)
        {
            if (_rotations.TryGetValue(pin, out var rotation))
            {
                rotation.Pinned = false;
                rotation.KeepUntil = clock.GetUtcNow() + RotationMemory;
            }
        }
    }

    /// <summary>False when the session ended or rotated again: writing these tokens would put a stale cookie back.</summary>
    public bool IsCurrent(string sessionId, TokenSet tokens)
    {
        lock (_gate)
        {
            return !_ended.ContainsKey(sessionId)
                && (!_latest.TryGetValue(sessionId, out var latest) || latest.TokenHash == Hash(tokens.RefreshToken));
        }
    }

    /// <summary>Signed out: a copy of the cookie is refused from now on, though its access token is still valid.</summary>
    public void End(string sessionId)
    {
        lock (_gate)
        {
            _ended[sessionId] = clock.GetUtcNow() + options.Value.SessionLifetime;
        }
    }

    public bool IsEnded(string sessionId)
    {
        lock (_gate)
        {
            return _ended.ContainsKey(sessionId);
        }
    }

    private async Task RefreshAsync(
        string sessionId,
        string key,
        Rotation rotation,
        TokenSet current,
        ClientContext client)
    {
        RefreshReply reply;

        try
        {
            reply = await api.RefreshAsync(current.RefreshToken, client);
        }
        catch (Exception exception)
        {
            lock (_gate)
            {
                _rotations.Remove(key);
            }

            rotation.Result.SetException(exception);
            return;
        }

        RefreshOutcome outcome;

        lock (_gate)
        {
            var now = clock.GetUtcNow();
            rotation.KeepUntil = now + RotationMemory;

            if (reply.Status == RefreshStatus.Ok)
            {
                var next = new TokenSet(
                    reply.AccessToken!,
                    reply.AccessExpiresAt,
                    reply.RefreshToken!,
                    now + options.Value.SessionLifetime);
                _latest[sessionId] = (Hash(next.RefreshToken), next.SessionExpiresAt);
                outcome = new RefreshOutcome(RefreshStatus.Ok, next);
            }
            else
            {
                if (reply.Status == RefreshStatus.Failed)
                {
                    // Not remembered: the next request tries again.
                    _rotations.Remove(key);
                }

                outcome = new RefreshOutcome(reply.Status, current, reply.StatusCode, reply.RetryAfter);
            }
        }

        rotation.Result.SetResult(outcome);
    }

    private void Purge(DateTimeOffset now)
    {
        foreach (var (key, rotation) in _rotations)
        {
            if (!rotation.Pinned && rotation.Result.Task.IsCompleted && rotation.KeepUntil <= now)
            {
                _rotations.Remove(key);
            }
        }

        foreach (var (key, latest) in _latest)
        {
            if (latest.Until <= now)
            {
                _latest.Remove(key);
            }
        }

        foreach (var (key, until) in _ended)
        {
            if (until <= now)
            {
                _ended.Remove(key);
            }
        }
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private sealed class Rotation
    {
        public TaskCompletionSource<RefreshOutcome> Result { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Pinned { get; set; } = true;

        public DateTimeOffset KeepUntil { get; set; }
    }
}
