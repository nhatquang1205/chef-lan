using System.Globalization;
using ChefLan.Commons.Results;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using Microsoft.Extensions.Logging;
using MiniExcelLibs;

namespace ChefLan.Infrastructure.Services.Spreadsheets;

internal sealed class MiniExcelSpreadsheetReader(ILogger<MiniExcelSpreadsheetReader> logger) : ISpreadsheetReader
{
    public Result<Spreadsheet> Read(byte[] content, int maxRows)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            IReadOnlyList<string> header = [];
            var rows = new List<SpreadsheetRow>();
            var number = 0;

            foreach (IDictionary<string, object?> row in stream.Query(useHeaderRow: false, excelType: ExcelType.XLSX))
            {
                number++;
                var cells = row.Values.Select(Text).ToList();

                if (number == 1)
                {
                    header = cells;
                    continue;
                }

                if (cells.All(string.IsNullOrWhiteSpace))
                {
                    continue;
                }

                rows.Add(new SpreadsheetRow(number, cells));

                if (rows.Count > maxRows)
                {
                    break;
                }
            }

            return new Spreadsheet(header, rows);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The library throws all sorts of types for a broken file.
            logger.LogWarning(ex, "Could not read an uploaded spreadsheet.");

            return StockErrors.ImportInvalidFile;
        }
    }

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
