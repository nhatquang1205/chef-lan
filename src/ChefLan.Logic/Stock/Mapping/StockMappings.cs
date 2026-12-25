using System.Globalization;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Stock.Contracts;

namespace ChefLan.Logic.Stock.Mapping;

internal static class StockMappings
{
    public const string TimeFormat = "HH:mm";

    public static ProductCategoryResponse ToResponse(this ProductCategory category, int productCount) =>
        new(category.Id, category.Name, category.SortOrder, productCount);

    public static ProductResponse ToResponse(this Product product) =>
        new(
            product.Id,
            product.Code,
            product.Name,
            product.Unit,
            product.Category is { } category ? new ProductCategoryRef(category.Id, category.Name) : null,
            product.SalePriceVnd,
            product.ShelfLifeDays,
            product.TrackStock,
            product.ImageUrl,
            product.KiotVietCode);

    public static ShiftResponse ToResponse(this Shift shift) =>
        new(
            shift.Id,
            shift.Name,
            shift.StartTime.ToString(TimeFormat, CultureInfo.InvariantCulture),
            shift.EndTime.ToString(TimeFormat, CultureInfo.InvariantCulture));

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
