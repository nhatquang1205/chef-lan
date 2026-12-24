using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChefLan.Admin.Bff.Tests;

/// <summary>The real BFF pipeline in front of two fake APIs listening on loopback.</summary>
public sealed class ProxyTests : IAsyncLifetime
{
    private const string Origin = "https://admin.example.com";
    private const string CookieName = "__Host-cheflan-admin";

    private readonly string _keys = Directory.CreateTempSubdirectory("bff-keys").FullName;
    private readonly List<string> _courseCalls = [];
    private WebApplication _courses = null!;
    private WebApplication _stock = null!;
    private WebApplicationFactory<Program> _bff = null!;
    private int _accessSeconds = 900;
    private int _issued;

    public async Task InitializeAsync()
    {
        _courses = await StartAsync(FakeCourses);
        _stock = await StartAsync(app => app.Map("/{**path}", (HttpContext c) => Echo("stock", c)));
        _bff = Bff(_stock.Urls.First());
    }

    public async Task DisposeAsync()
    {
        await _bff.DisposeAsync();
        await _courses.DisposeAsync();
        await _stock.DisposeAsync();
        Directory.Delete(_keys, recursive: true);
    }

    [Fact]
    public async Task Login_sets_one_cookie_and_returns_no_token()
    {
        using var client = Client();

        var response = await LoginAsync(client);
        var body = await response.Content.ReadAsStringAsync();
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("access-", body);
        Assert.DoesNotContain("refresh-", body);
        Assert.StartsWith(CookieName + "=", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("path=/", cookie);
        Assert.Contains("expires=", cookie);
        Assert.DoesNotContain("domain=", cookie);
    }

    [Fact]
    public async Task Routes_by_prefix_injects_the_token_and_strips_the_callers_headers()
    {
        using var client = Client();
        var cookie = CookieOf(await LoginAsync(client));

        var stock = await GetAsync(client, "/api/v1/stock/products?page=2", cookie);
        var courses = await GetAsync(client, "/api/v1/admins/courses", cookie);

        Assert.Equal("stock", (await Json(stock)).GetProperty("cluster").GetString());
        var echo = await Json(courses);
        Assert.Equal("courses", echo.GetProperty("cluster").GetString());
        Assert.Equal("Bearer access-1", echo.GetProperty("authorization").GetString());
        Assert.Equal("", echo.GetProperty("cookie").GetString());
    }

    [Fact]
    public async Task Without_a_session_the_api_is_not_called()
    {
        using var client = Client();

        var response = await GetAsync(client, "/api/v1/admins/courses", cookie: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("bff.not_signed_in", (await Json(response)).GetProperty("code").GetString());
        Assert.Empty(_courseCalls);
    }

    [Theory]
    [InlineData("/api/v1/admins/auth/login")]
    [InlineData("/api/v1/admins/auth/refresh")]
    [InlineData("/api/v1/admins/auth/logout/")]
    [InlineData("/API/V1/Admins/Auth/Refresh")]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/auth/invitations/accept")]
    [InlineData("/api/v1/payments/sepay/ipn")]
    [InlineData("/api/v1/admins/%2561uth/refresh")]
    [InlineData("/api/v1/stock/%252e%252e/auth/login")]
    [InlineData("/api/v1/admins%5Cauth%5Crefresh")]
    public async Task Blocked_paths_are_404(string path)
    {
        using var client = Client();
        var cookie = CookieOf(await LoginAsync(client));
        _courseCalls.Clear();

        var response = await SendAsync(client, HttpMethod.Post, path, cookie, Origin, new { });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_courseCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.test")]
    public async Task A_write_from_elsewhere_is_403(string? origin)
    {
        using var client = Client();

        foreach (var path in new[] { "/api/bff/login", "/api/bff/logout", "/api/v1/admins/courses" })
        {
            var response = await SendAsync(client, HttpMethod.Post, path, null, origin, new { });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("bff.bad_origin", (await Json(response)).GetProperty("code").GetString());
        }

        Assert.Empty(_courseCalls);
    }

    [Fact]
    public async Task Upstream_errors_pass_through_on_login()
    {
        using var client = Client();

        var response = await SendAsync(
            client, HttpMethod.Post, "/api/bff/login", null, Origin, new { email = "locked@example.com", password = "x" });

        Assert.Equal(HttpStatusCode.Locked, response.StatusCode);
        Assert.Equal("identity.account_locked", (await Json(response)).GetProperty("code").GetString());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Logout_drops_the_cookie_and_a_copy_of_it_is_refused()
    {
        using var client = Client();
        var cookie = CookieOf(await LoginAsync(client));

        var logout = await SendAsync(client, HttpMethod.Post, "/api/bff/logout", cookie, Origin, null);
        var after = await GetAsync(client, "/api/v1/admins/courses", cookie);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("01 Jan 1970", Assert.Single(logout.Headers.GetValues("Set-Cookie")));
        Assert.Contains("POST /api/v1/admins/auth/logout", _courseCalls);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task A_password_change_ends_the_session_even_when_the_same_request_refreshed()
    {
        _accessSeconds = 1;
        using var client = Client();
        var cookie = CookieOf(await LoginAsync(client));
        _accessSeconds = 900;

        var change = await SendAsync(
            client, HttpMethod.Post, "/api/v1/admins/auth/change-password", cookie, Origin, new { });
        var after = await GetAsync(client, "/api/bff/me", cookie);

        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Contains("01 Jan 1970", Assert.Single(change.Headers.GetValues("Set-Cookie")));
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Parallel_calls_at_expiry_refresh_once_and_all_get_the_new_cookie()
    {
        _accessSeconds = 1;
        using var client = Client();
        var cookie = CookieOf(await LoginAsync(client));
        _accessSeconds = 900;
        await Task.Delay(TimeSpan.FromSeconds(1.2));

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => GetAsync(client, "/api/v1/admins/courses", cookie)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.All(responses, r => Assert.StartsWith(CookieName, r.Headers.GetValues("Set-Cookie").Single()));
        Assert.Single(_courseCalls, c => c == "POST /api/v1/admins/auth/refresh");
    }

    [Fact]
    public async Task A_refreshed_cookie_survives_an_unreachable_upstream()
    {
        _accessSeconds = 1;
        await using var bff = Bff("http://127.0.0.1:1");
        using var client = Client(bff);
        var cookie = CookieOf(await LoginAsync(client));

        var response = await GetAsync(client, "/api/v1/stock/products", cookie);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.StartsWith(CookieName, response.Headers.GetValues("Set-Cookie").Single());
    }

    private WebApplicationFactory<Program> Bff(string stockUrl) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing")
            .UseSetting("Bff:CoursesApiBaseUrl", _courses.Urls.First())
            .UseSetting("Bff:StockApiBaseUrl", stockUrl)
            .UseSetting("Bff:DataProtectionKeysPath", _keys)
            .UseSetting("Bff:AllowedOrigins:0", Origin)
            .UseSetting("Serilog:MinimumLevel:Default", "Fatal"));

    private HttpClient Client(WebApplicationFactory<Program>? bff = null) =>
        (bff ?? _bff).CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client) => SendAsync(
        client, HttpMethod.Post, "/api/bff/login", null, Origin, new { email = "staff@example.com", password = "x" });

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? cookie) =>
        SendAsync(client, HttpMethod.Get, path, cookie, null, null);

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string path, string? cookie, string? origin, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer forged");

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private static string CookieOf(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<WebApplication> StartAsync(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        map(app);
        await app.StartAsync();
        return app;
    }

    private void FakeCourses(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            lock (_courseCalls)
            {
                _courseCalls.Add($"{context.Request.Method} {context.Request.Path}");
            }

            await next(context);
        });
        app.MapPost("/api/v1/admins/auth/login", (JsonElement body) =>
            body.GetProperty("email").GetString() == "locked@example.com"
                ? Results.Problem(
                    statusCode: StatusCodes.Status423Locked,
                    extensions: new Dictionary<string, object?> { ["code"] = "identity.account_locked" })
                : Results.Ok(Pair()));
        app.MapPost("/api/v1/admins/auth/refresh", () => Results.Ok(Pair()));
        app.MapPost("/api/v1/admins/auth/logout", () => Results.NoContent());
        app.MapPost("/api/v1/admins/auth/change-password", () => Results.NoContent());
        app.Map("/{**path}", (HttpContext c) => Echo("courses", c));
    }

    private object Pair()
    {
        var number = Interlocked.Increment(ref _issued);

        return new
        {
            accessToken = $"access-{number}",
            accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(_accessSeconds),
            refreshToken = $"refresh-{number}",
            user = new { id = 1, email = "staff@example.com", displayName = "Staff", permissions = new[] { "x" } },
        };
    }

    private static object Echo(string cluster, HttpContext context) => new
    {
        cluster,
        path = context.Request.Path.Value,
        authorization = context.Request.Headers.Authorization.ToString(),
        cookie = context.Request.Headers.Cookie.ToString(),
    };
}
