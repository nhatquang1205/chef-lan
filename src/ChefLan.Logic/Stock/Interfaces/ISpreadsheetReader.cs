using ChefLan.Commons.Results;

namespace ChefLan.Logic.Stock.Interfaces;

/// <summary>A sheet as text: row 1 is the header; cell i of a row belongs to header i.</summary>
public sealed record Spreadsheet(IReadOnlyList<string> Header, IReadOnlyList<SpreadsheetRow> Rows);

/// <param name="Number">The row in the spreadsheet (header = 1).</param>
public sealed record SpreadsheetRow(int Number, IReadOnlyList<string> Cells);

public interface ISpreadsheetReader
{
    /// <summary>
    /// The first sheet of an .xlsx file, or StockErrors.ImportInvalidFile. Numbers are written with the invariant
    /// culture, blank rows are left out, and reading stops once there are more than <paramref name="maxRows"/> rows.
    /// </summary>
    Result<Spreadsheet> Read(byte[] content, int maxRows);
}
