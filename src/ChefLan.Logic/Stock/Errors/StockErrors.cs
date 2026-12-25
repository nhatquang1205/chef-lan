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

    public static Error SessionNotFound(long id) =>
        Error.NotFound("stock.session_not_found", $"Shift session {id} was not found.");

    public static Error BatchNotFound(long id) =>
        Error.NotFound("stock.batch_not_found", $"Batch {id} was not found.");

    public static Error UnknownShift(long id) =>
        Error.Validation("stock.unknown_shift", $"Shift {id} does not exist.");

    public static Error UnknownProduct(long id) =>
        Error.Validation("stock.unknown_product", $"Product {id} does not exist.");

    public static Error ProductNotTracked(string code) =>
        Error.Validation("stock.product_not_tracked", $"Product {code} is not stock-tracked.");

    public static Error CountMissing(IEnumerable<string> codes) =>
        Error.Validation("stock.count_missing", $"Count these products: {string.Join(", ", codes)}.");

    public static readonly Error ImportNoFile =
        Error.Validation("stock.import_no_file", "Attach the file as a form field named 'file'.");

    public static readonly Error ImportTooLarge =
        Error.Validation("stock.import_too_large", "The file may be at most 5 MB and 5000 rows.");

    public static readonly Error ImportInvalidFile =
        Error.Validation("stock.import_invalid_file", "The file is not a readable .xlsx workbook.");

    public static Error ImportMissingColumns(IEnumerable<string> headers) =>
        Error.Validation("stock.import_missing_columns", $"Missing columns: {string.Join(", ", headers)}.");

    public static readonly Error BatchNotPending =
        Error.Conflict("stock.batch_not_pending", "This batch has already been approved.");

    public static readonly Error BatchNotYours =
        Error.Forbidden("stock.batch_not_yours", "Only the person who entered this batch may change it.");

    public static readonly Error NoOpenSession =
        Error.Conflict("stock.no_open_session", "No shift is open. Take over a shift first.");

    public static readonly Error SessionStillOpen =
        Error.Conflict("stock.session_still_open", "The current shift has not been closed yet.");

    public static readonly Error ShiftOrder =
        Error.Conflict("stock.shift_order", "The new shift must come after the last one.");

    public static readonly Error BatchesPending =
        Error.Conflict("stock.batches_pending", "Approve every waiting batch before closing the shift.");

    public static readonly Error SessionLocked =
        Error.Conflict("stock.session_locked", "This shift is locked: the next one has taken over.");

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
