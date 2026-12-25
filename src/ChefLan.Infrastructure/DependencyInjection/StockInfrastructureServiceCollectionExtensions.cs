using ChefLan.DB.Contexts;
using ChefLan.DB.DependencyInjection;
using ChefLan.Infrastructure.Repositories;
using ChefLan.Infrastructure.Repositories.Stock;
using ChefLan.Infrastructure.Services.KiotViet;
using ChefLan.Infrastructure.Services.Spreadsheets;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ChefLan.Infrastructure.DependencyInjection;

/// <summary>The stock API's counterpart of AddChefLanInfrastructure: stock persistence, spreadsheets and KiotViet; no email, storage or video.</summary>
public static class StockInfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddStockInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddStockDataAccess(configuration, environment);

        services.AddScoped<IUnitOfWork, UnitOfWork<StockDbContext>>();
        services.AddScoped<IProductCategoryRepository, ProductCategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IShiftSessionRepository, ShiftSessionRepository>();
        services.AddScoped<IBatchRepository, BatchRepository>();
        services.AddSingleton<ISpreadsheetReader, MiniExcelSpreadsheetReader>();

        services.AddScoped<IKiotVietSalesRepository, KiotVietSalesRepository>();

        services.AddOptions<KiotVietOptions>()
            .Bind(configuration.GetSection(KiotVietOptions.SectionName))
            .Validate(
                o => o.PollSeconds >= KiotVietOptions.MinimumPollSeconds,
                "KiotViet:PollSeconds must be at least 60.")
            .ValidateOnStart();
        services.AddSingleton<IKiotVietSettings>(sp => sp.GetRequiredService<IOptions<KiotVietOptions>>().Value);

        // No client loggers, redirects or cookies: nothing about these calls should leave the adapter.
        services.AddHttpClient<IKiotVietClient, KiotVietClient>(client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();

        return services;
    }
}
