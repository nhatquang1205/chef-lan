using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChefLan.Admin.Bff.Session;

internal enum RefreshStatus
{
    Ok,

    /// <summary>The API refused the refresh token: the session is over.</summary>
    Rejected,

    /// <summary>The API could not answer (down, rate limited). The session may well be fine.</summary>
    Failed,
}

internal sealed record RefreshReply(
    RefreshStatus Status,
    string? AccessToken = null,
    DateTimeOffset AccessExpiresAt = default,
    string? RefreshToken = null,
    int? StatusCode = null,
    string? RetryAfter = null);

internal interface IStaffAuthApi
{
    Task<RefreshReply> RefreshAsync(string refreshToken, ClientContext client);
}

/// <summary>Body of the API's staff login and refresh answers. <c>User</c> is passed on untouched.</summary>
internal sealed record StaffAuthBody(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    JsonElement User);

/// <summary>The BFF's own calls to the courses API (everything else goes through the proxy).</summary>
internal sealed class StaffAuthApi(IHttpClientFactory clients, ILogger<StaffAuthApi> logger) : IStaffAuthApi
{
    public const string ClientName = "courses-api";

    private const string Base = "api/v1/admins/";

    // No cancellation on purpose: once the API has rotated the token, abandoning the answer would leave the browser
    // holding a used token, and presenting it again revokes every session of the account.
    public async Task<RefreshReply> RefreshAsync(string refreshToken, ClientContext client)
    {
        try
        {
            using var response = await SendAsync(
                HttpMethod.Post, "auth/refresh", client, JsonContent.Create(new { refreshToken }));

            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadFromJsonAsync<StaffAuthBody>();

                return body is { AccessToken.Length: > 0, RefreshToken.Length: > 0 }
                    ? new RefreshReply(
                        RefreshStatus.Ok, body.AccessToken, body.AccessTokenExpiresAt, body.RefreshToken)
                    : new RefreshReply(RefreshStatus.Failed);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized
                || await ProblemCodeAsync(response) == "identity.invalid_refresh_token")
            {
                return new RefreshReply(RefreshStatus.Rejected);
            }

            logger.LogWarning("Token refresh failed with status {Status}", (int)response.StatusCode);

            return new RefreshReply(
                RefreshStatus.Failed,
                StatusCode: (int)response.StatusCode,
                RetryAfter: response.Headers.RetryAfter?.ToString());
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException)
        {
            logger.LogWarning(exception, "Token refresh failed: the courses API did not answer properly");
            return new RefreshReply(RefreshStatus.Failed);
        }
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        ClientContext client,
        HttpContent? content = null,
        string? accessToken = null,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(method, Base + path) { Content = content };
        client.ApplyTo(request);

        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await clients.CreateClient(ClientName).SendAsync(request, cancellationToken);
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();

            return problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("code", out var code)
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
