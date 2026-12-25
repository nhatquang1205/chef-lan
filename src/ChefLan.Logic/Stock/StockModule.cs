using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Services;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace ChefLan.Logic.Stock;

/// <summary>
/// The only public DI entry point for the Stock domain. Not part of AddChefLanLogic(): the stock API
/// calls this alone, and the Courses API does not register stock.
/// </summary>
public static class StockModule
{
    public static IServiceCollection AddStockModule(this IServiceCollection services)
    {
        services.AddScoped<IProductCategoryService, ProductCategoryService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IProductImportService, ProductImportService>();
        services.AddScoped<IShiftService, ShiftService>();
        services.AddScoped<IBatchService, BatchService>();
        services.AddScoped<IShiftSessionService, ShiftSessionService>();
        services.AddScoped<IStockReportService, StockReportService>();
        services.AddScoped<IKiotVietSalesService, KiotVietSalesService>();
        services.AddScoped<IKiotVietSalesSync, KiotVietSalesSync>();
        services.AddSingleton<KiotVietSession>();

        services.AddValidatorsFromAssemblyContaining<IProductService>(
            includeInternalTypes: true,
            filter: f => f.ValidatorType.Namespace == typeof(StockModule).Namespace + ".Validators");

        return services;
    }
}
