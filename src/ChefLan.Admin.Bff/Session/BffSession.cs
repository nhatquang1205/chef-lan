using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using ChefLan.Admin.Bff.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace ChefLan.Admin.Bff.Session;

/// <summary>The staff session in the encrypted cookie. The only place that reads or writes tokens there.</summary>
internal sealed class BffSession(TokenRefresher refresher, TimeProvider clock, IOptions<BffOptions> options)
{
    private const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string SessionIdClaim = "sid";

    private const string AccessTokenName = "access_token";
    private const string AccessExpiresName = "access_expires_at";
    private const string RefreshTokenName = "refresh_token";
    private const string SessionExpiresName = "session_expires_at";

    public Task SignInAsync(HttpContext context, StaffAuthBody body)
    {
        var claims = new[]
        {
            new Claim("sub", Text(body.User, "id")),
            new Claim("name", Text(body.User, "displayName")),
            new Claim("email", Text(body.User, "email")),
            new Claim(SessionIdClaim, Guid.NewGuid().ToString("N")),
        };
        var tokens = new TokenSet(
            body.AccessToken,
            body.AccessTokenExpiresAt,
            body.RefreshToken,
            clock.GetUtcNow() + options.Value.SessionLifetime);

        return WriteAsync(context, new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme)), tokens);
    }

    /// <summary>
    /// The access token to call an API with, refreshed first if it is about to expire. Null when there is none; the
    /// problem response has then been written.
    /// </summary>
    public async Task<string?> GetAccessTokenAsync(HttpContext context)
    {
        var (principal, tokens) = await ReadAsync(context);

        if (principal is null || tokens is null || refresher.IsEnded(SessionId(principal)))
        {
            await RejectAsync(context, BffProblems.NotSignedIn);
            return null;
        }

        var sessionId = SessionId(principal);
        var outcome = await RefreshAsync(context, sessionId, tokens);

        if (outcome.Status == RefreshStatus.Rejected)
        {
            refresher.End(sessionId);
            await RejectAsync(context, BffProblems.SessionExpired);
            return null;
        }

        if (outcome.Status == RefreshStatus.Failed && outcome.Tokens.AccessExpiresAt <= clock.GetUtcNow())
        {
            if (outcome.RetryAfter is not null)
            {
                context.Response.Headers.RetryAfter = outcome.RetryAfter;
            }

            var status = outcome.StatusCode == StatusCodes.Status429TooManyRequests
                ? StatusCodes.Status429TooManyRequests
                : StatusCodes.Status502BadGateway;
            await BffProblems.WriteAsync(context, status, BffProblems.UpstreamUnavailable);
            return null;
        }

        if (refresher.IsEnded(sessionId))
        {
            await RejectAsync(context, BffProblems.NotSignedIn);
            return null;
        }

        var next = outcome.Tokens;

        if (next.RefreshToken != tokens.RefreshToken)
        {
            // Written as the response starts, not now: by then another request may have rotated again or signed out.
            context.Response.OnStarting(() => refresher.IsCurrent(sessionId, next)
                ? WriteAsync(context, principal, next)
                : Task.CompletedTask);
        }

        return next.AccessToken;
    }

    /// <summary>Ends the session and drops the cookie.</summary>
    public async Task SignOutAsync(HttpContext context)
    {
        var (principal, _) = await ReadAsync(context);

        if (principal is not null)
        {
            refresher.End(SessionId(principal));
        }

        await context.SignOutAsync(Scheme);
    }

    /// <summary>
    /// Ends the session and returns tokens the API will still accept for its logout (which needs a valid access token,
    /// so an expired one is refreshed first). Null without a session or when none can be had.
    /// </summary>
    public async Task<TokenSet?> EndAsync(HttpContext context)
    {
        var (principal, tokens) = await ReadAsync(context);
        await context.SignOutAsync(Scheme);

        if (principal is null || tokens is null || refresher.IsEnded(SessionId(principal)))
        {
            return null;
        }

        var sessionId = SessionId(principal);
        refresher.End(sessionId);
        var outcome = await RefreshAsync(context, sessionId, tokens);

        return outcome.Status == RefreshStatus.Rejected ? null : outcome.Tokens;
    }

    private async Task<RefreshOutcome> RefreshAsync(HttpContext context, string sessionId, TokenSet tokens)
    {
        var outcome = await refresher.EnsureFreshAsync(
            sessionId, tokens, ClientContext.From(context), context.RequestAborted);

        if (outcome.Pin is { } pin)
        {
            context.Response.OnCompleted(() =>
            {
                refresher.Release(pin);
                return Task.CompletedTask;
            });
        }

        return outcome;
    }

    private static async Task RejectAsync(HttpContext context, string code)
    {
        await context.SignOutAsync(Scheme);
        await BffProblems.WriteAsync(context, StatusCodes.Status401Unauthorized, code);
    }

    private static async Task<(ClaimsPrincipal? Principal, TokenSet? Tokens)> ReadAsync(HttpContext context)
    {
        var result = await context.AuthenticateAsync(Scheme);

        if (!result.Succeeded || result.Principal.FindFirst(SessionIdClaim) is null)
        {
            return (null, null);
        }

        var properties = result.Properties;
        var access = properties.GetTokenValue(AccessTokenName);
        var refresh = properties.GetTokenValue(RefreshTokenName);

        if (access is null
            || refresh is null
            || !TryParse(properties.GetTokenValue(AccessExpiresName), out var accessExpiresAt)
            || !TryParse(properties.GetTokenValue(SessionExpiresName), out var sessionExpiresAt))
        {
            return (null, null);
        }

        return (result.Principal, new TokenSet(access, accessExpiresAt, refresh, sessionExpiresAt));
    }

    private static Task WriteAsync(HttpContext context, ClaimsPrincipal principal, TokenSet tokens)
    {
        var properties = new AuthenticationProperties
        {
            IsPersistent = true,
            AllowRefresh = false,
            ExpiresUtc = tokens.SessionExpiresAt,
        };
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = AccessTokenName, Value = tokens.AccessToken },
            new AuthenticationToken { Name = AccessExpiresName, Value = Format(tokens.AccessExpiresAt) },
            new AuthenticationToken { Name = RefreshTokenName, Value = tokens.RefreshToken },
            new AuthenticationToken { Name = SessionExpiresName, Value = Format(tokens.SessionExpiresAt) },
        ]);

        return context.SignInAsync(Scheme, principal, properties);
    }

    private static string SessionId(ClaimsPrincipal principal) => principal.FindFirst(SessionIdClaim)!.Value;

    private static string Text(JsonElement user, string property) =>
        user.ValueKind == JsonValueKind.Object && user.TryGetProperty(property, out var value)
            ? value.ToString()
            : "";

    private static string Format(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    private static bool TryParse(string? value, out DateTimeOffset result) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out result);
}
