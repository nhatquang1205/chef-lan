using ChefLan.Commons.Results;

namespace ChefLan.Logic.Stock.Errors;

public static class StockErrors
{
    public static Error CategoryNotFound(long id) =>
        Error.NotFound("stock.category_not_found", $"Product category {id} was not found.");

    public static Error ProductNotFound(long id) =>
        Error.NotFound("stock.product_not_found", $"Product {id} was not found.");

    public static Error ShiftNotFound(long id) =>
        Error.NotFound("stock.shift_not_found", $"Shift {id} was not found.");

    public static Error UnknownCategory(long id) =>
        Error.Validation("stock.unknown_category", $"Product category {id} does not exist.");

    public static readonly Error CategoryInUse =
        Error.Conflict("stock.category_in_use", "This category still has products. Move them out first.");

    public static readonly Error CategoryNameTaken =
        Error.Conflict("stock.category_name_taken", "Another category already has this name.");

    public static readonly Error ProductCodeTaken =
        Error.Conflict("stock.product_code_taken", "Another product already has this code.");

    public static readonly Error ShiftNameTaken =
        Error.Conflict("stock.shift_name_taken", "Another shift already has this name.");

    public static readonly Error ShiftOverlap =
        Error.Conflict("stock.shift_overlap", "These hours overlap another shift.");
}
