using System.Net.Http.Headers;
using ChefLan.Admin.Bff.Session;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Transforms;

namespace ChefLan.Admin.Bff.Proxy;

internal static class ProxyConfiguration
{
    private const string Courses = "courses";
    private const string Stock = "stock";

    private static readonly object AccessTokenKey = new();
    private static readonly PathString Uploads = "/api/v1/admins/uploads";

    public static IServiceCollection AddBffProxy(this IServiceCollection services, BffOptions options)
    {
        services
            .AddReverseProxy()
            .LoadFromMemory(
                [
                    Route(Stock, "/api/v1/stock/{**rest}"),
                    Route(Courses, "/api/v1/{**rest}"),
                ],
                [
                    // Long enough for a large video upload, which the courses API streams on to Bunny.
                    Cluster(Courses, options.CoursesApiBaseUrl, TimeSpan.FromMinutes(30)),
                    Cluster(Stock, options.StockApiBaseUrl, null),
                ])
            .AddTransforms(builder =>
            {
                builder.AddRequestTransform(transform =>
                {
                    var headers = transform.ProxyRequest.Headers;
                    headers.Remove("Authorization");
                    headers.Remove("Cookie");

                    if (transform.HttpContext.Items[AccessTokenKey] is string token)
                    {
                        headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    }

                    return ValueTask.CompletedTask;
                });

                // The API revokes every refresh token of the user on a password change, this session's included.
                builder.AddResponseTransform(async transform =>
                {
                    if (transform.ProxyResponse is { IsSuccessStatusCode: true }
                        && BlockedPaths.IsChangePassword(transform.HttpContext.Request.Path))
                    {
                        await transform.HttpContext.RequestServices
                            .GetRequiredService<BffSession>()
                            .SignOutAsync(transform.HttpContext);
                    }
                });
            });

        return services;
    }

    public static void MapBffProxy(this WebApplication app) =>
        app.MapReverseProxy(pipeline => pipeline.Use(async (context, next) =>
            {
                var token = await context.RequestServices.GetRequiredService<BffSession>()
                    .GetAccessTokenAsync(context);

                if (token is null)
                {
                    return;
                }

                context.Items[AccessTokenKey] = token;

                // A slow upload must not be killed by the minimum-data-rate rule; the API does the same.
                if (context.Request.Path.StartsWithSegments(Uploads)
                    && context.Features.Get<IHttpMinRequestBodyDataRateFeature>() is { } rate)
                {
                    rate.MinDataRate = null;
                }

                await next();
            }))
            // No size limit here: bodies are streamed, and the APIs enforce their own limits.
            .WithMetadata(new DisableRequestSizeLimitAttribute());

    private static RouteConfig Route(string cluster, string path) => new()
    {
        RouteId = cluster,
        ClusterId = cluster,
        Match = new RouteMatch { Path = path },
    };

    private static ClusterConfig Cluster(string id, string baseUrl, TimeSpan? activityTimeout) => new()
    {
        ClusterId = id,
        Destinations = new Dictionary<string, DestinationConfig> { [id] = new() { Address = baseUrl } },
        HttpRequest = activityTimeout is null ? null : new ForwarderRequestConfig { ActivityTimeout = activityTimeout },
    };
}
