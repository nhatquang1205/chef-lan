using ChefLan.Commons.Auth;
using ChefLan.Commons.DependencyInjection;
using ChefLan.Commons.Web;
using ChefLan.DB.DependencyInjection;
using ChefLan.Infrastructure.DependencyInjection;
using ChefLan.Logic.Stock;
using ChefLan.Stock.API.Workers;
using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration.Json;
using Scalar.AspNetCore;
using Serilog;
using System.Text.Json.Serialization;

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

// --- commons + application + infrastructure ---------------------------------------
builder.Services.AddChefLanCommons();
builder.Services.AddStockModule();
builder.Services.AddStockInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddHostedService<KiotVietSyncWorker>();

// --- auth: staff tokens only, so no customer signing key is needed here ------------
builder.Services.AddChefLanStaffAuth(builder.Configuration);
builder.Services.AddChefLanAuthorization();

// --- web ---------------------------------------------------------------------------
builder.Services
    .AddControllers(o => o.Filters.Add<ValidationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// OpenAPI reads the minimal-API options, not MVC's.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddChefLanOpenApi(
    "ChefLan Stock API",
    "Bakery stock. Staff only (Internal token), reached through the admin BFF.",
    OpenApiBearer.Staff);

// No CORS: only the BFF calls this API.
builder.Services
    .AddHealthChecks()
    .AddNpgSql(
        builder.Configuration.GetConnectionString(DbServiceCollectionExtensions.ConnectionStringName)!,
        name: "postgres");

var app = builder.Build();

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture),
    SupportedCultures = [CultureInfo.InvariantCulture],
    SupportedUICultures = [CultureInfo.InvariantCulture],
    RequestCultureProviders = [],
});
app.UseExceptionHandler();
app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseChefLanCurrentUser();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
