using ChefLan.DB.Contexts;
using ChefLan.DB.DependencyInjection;
using ChefLan.Infrastructure.Repositories;
using ChefLan.Infrastructure.Repositories.Stock;
using ChefLan.Infrastructure.Services.Spreadsheets;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ChefLan.Infrastructure.DependencyInjection;

/// <summary>The stock API's counterpart of AddChefLanInfrastructure: stock persistence only, no technical services.</summary>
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

        return services;
    }
}
