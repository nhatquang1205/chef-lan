using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ChefLan.Admin.Bff.Security;
using ChefLan.Admin.Bff.Session;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Admin.Bff.Endpoints;

/// <summary>The BFF's own endpoints. None of them ever returns a token.</summary>
internal static class BffEndpoints
{
    private const int MaxLoginBytes = 16 * 1024;

    public static void MapBffEndpoints(this WebApplication app)
    {
        var bff = app.MapGroup("/api/bff").AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

        bff.MapGet("/health", () => Results.Ok());
        bff.MapPost("/login", LoginAsync).WithMetadata(new RequestSizeLimitAttribute(MaxLoginBytes));
        bff.MapPost("/logout", LogoutAsync);
        bff.MapGet("/me", MeAsync);
    }

    // The body goes to the API as received, so validation, lockout and rate limiting are the API's.
    private static async Task LoginAsync(HttpContext context, StaffAuthApi api, BffSession session)
    {
        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted);
        var content = new ByteArrayContent(body.ToArray());

        if (MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var contentType))
        {
            content.Headers.ContentType = contentType;
        }

        try
        {
            using var response = await api.SendAsync(
                HttpMethod.Post, "auth/login", ClientContext.From(context), content,
                cancellationToken: context.RequestAborted);

            if (!response.IsSuccessStatusCode)
            {
                await CopyAsync(response, context);
                return;
            }

            var tokens = await response.Content.ReadFromJsonAsync<StaffAuthBody>(context.RequestAborted)
                ?? throw new JsonException("Empty login answer.");

            await session.SignInAsync(context, tokens);
            await context.Response.WriteAsJsonAsync(new { user = tokens.User }, context.RequestAborted);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            await BffProblems.WriteAsync(context, StatusCodes.Status502BadGateway, BffProblems.UpstreamUnavailable);
        }
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        StaffAuthApi api,
        BffSession session,
        ILogger<StaffAuthApi> logger)
    {
        var tokens = await session.EndAsync(context);

        if (tokens is not null)
        {
            try
            {
                using var response = await api.SendAsync(
                    HttpMethod.Post, "auth/logout", ClientContext.From(context),
                    JsonContent.Create(new { refreshToken = tokens.RefreshToken }), tokens.AccessToken);

                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning("Logout at the courses API failed with {Status}", (int)response.StatusCode);
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
            {
                logger.LogWarning(exception, "Logout at the courses API failed");
            }
        }

        return Results.NoContent();
    }

    private static async Task MeAsync(HttpContext context, StaffAuthApi api, BffSession session)
    {
        var accessToken = await session.GetAccessTokenAsync(context);

        if (accessToken is null)
        {
            return;
        }

        try
        {
            using var response = await api.SendAsync(
                HttpMethod.Get, "me", ClientContext.From(context), accessToken: accessToken,
                cancellationToken: context.RequestAborted);
            await CopyAsync(response, context);
        }
        catch (HttpRequestException)
        {
            await BffProblems.WriteAsync(context, StatusCodes.Status502BadGateway, BffProblems.UpstreamUnavailable);
        }
    }

    private static async Task CopyAsync(HttpResponseMessage response, HttpContext context)
    {
        context.Response.StatusCode = (int)response.StatusCode;

        if (response.Content.Headers.ContentType is { } contentType)
        {
            context.Response.ContentType = contentType.ToString();
        }

        if (response.Headers.RetryAfter is { } retryAfter)
        {
            context.Response.Headers.RetryAfter = retryAfter.ToString();
        }

        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
}
