using System.Net;
using ChefLan.Admin.Bff;
using ChefLan.Admin.Bff.Endpoints;
using ChefLan.Admin.Bff.Proxy;
using ChefLan.Admin.Bff.Security;
using ChefLan.Admin.Bff.Session;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration.Json;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// appsettings.Local.json: untracked local overrides, placed after the appsettings*.json files and before
// user-secrets and environment variables. Same as ChefLan.Courses.API/Program.cs.
var configurationSources = builder.Configuration.Sources;
var lastAppSettingsIndex = -1;

for (var i = 0; i < configurationSources.Count; i++)
{
    if (configurationSources[i] is JsonConfigurationSource json &&
        json.Path?.StartsWith("appsettings.", StringComparison.OrdinalIgnoreCase) == true)
    {
        lastAppSettingsIndex = i;
    }
}

configurationSources.Insert(lastAppSettingsIndex + 1, new JsonConfigurationSource
{
    Path = "appsettings.Local.json",
    Optional = true,
    ReloadOnChange = true,
});

builder.Host.UseSerilog((context, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext());

var section = builder.Configuration.GetSection(BffOptions.SectionName);
var options = section.Get<BffOptions>() ?? new BffOptions();
options.Validate();
builder.Services.Configure<BffOptions>(section);

// --- session cookie ----------------------------------------------------------------
// Keys on disk under a fixed application name: a restart or redeploy must not sign everyone out.
builder.Services
    .AddDataProtection()
    .SetApplicationName("ChefLan.Admin.Bff")
    .PersistKeysToFileSystem(new DirectoryInfo(
        Path.GetFullPath(options.DataProtectionKeysPath, builder.Environment.ContentRootPath)));

var isDevelopment = builder.Environment.IsDevelopment();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(cookie =>
    {
        // __Host- and Secure need https, which local development does not have.
        cookie.Cookie.Name = isDevelopment ? "cheflan-admin" : "__Host-cheflan-admin";
        cookie.Cookie.SecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        cookie.Cookie.HttpOnly = true;
        cookie.Cookie.SameSite = SameSiteMode.Strict;
        cookie.Cookie.Path = "/";
        cookie.ExpireTimeSpan = options.SessionLifetime;
        // The cookie lives as long as the refresh token; only a token refresh extends it.
        cookie.SlidingExpiration = false;
    });

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient(StaffAuthApi.ClientName, client =>
    {
        client.BaseAddress = new Uri(options.CoursesApiBaseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(30);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false,
    });
builder.Services.AddSingleton<StaffAuthApi>();
builder.Services.AddSingleton<IStaffAuthApi>(services => services.GetRequiredService<StaffAuthApi>());
builder.Services.AddSingleton<TokenRefresher>();
builder.Services.AddSingleton<BffSession>();

builder.Services.AddBffProxy(options);
builder.Services.AddProblemDetails();

// nginx is in front: take the visitor's address from it, and from nowhere else. YARP then passes it to the APIs.
var knownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];

if (knownProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(forwarded =>
    {
        forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        forwarded.KnownIPNetworks.Clear();
        forwarded.KnownProxies.Clear();

        foreach (var proxy in knownProxies)
        {
            forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
        }
    });
}

var app = builder.Build();

if (options.AllowedOrigins.Length == 0)
{
    app.Logger.LogWarning("Bff:AllowedOrigins is empty: every request other than GET and HEAD will be refused.");
}

if (knownProxies.Length > 0)
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler();
app.UseSerilogRequestLogging();

var originCheck = new OriginCheck(options.AllowedOrigins);

app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api => api.Use(async (context, next) =>
{
    if (!originCheck.IsAllowed(context.Request.Method, context.Request.Headers.Origin))
    {
        await BffProblems.WriteAsync(context, StatusCodes.Status403Forbidden, BffProblems.BadOrigin);
        return;
    }

    if (BlockedPaths.IsBlocked(context.Request.Path))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next(context);
}));

app.MapBffEndpoints();
app.MapBffProxy();

app.Run();
