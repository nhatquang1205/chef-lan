using System.Globalization;
using System.Text.Json;

namespace ChefLan.Logic.Stock.Services;

internal sealed record KiotVietInvoiceRef(long Id, int Status);

internal sealed record KiotVietInvoicePage(IReadOnlyList<KiotVietInvoiceRef> Items, int TotalPages);

internal sealed record KiotVietInvoiceLine(string ProductCode, string? ProductName, decimal Quantity);

internal sealed record KiotVietInvoice(int Status, DateTime PurchasedAtUtc, IReadOnlyList<KiotVietInvoiceLine> Lines);

/// <summary>
/// Reads KiotViet's answers. ALL of the reading is here, since the API is unofficial and may change. Anything not as
/// expected returns null, never a guess.
/// </summary>
internal static class KiotVietParser
{
    private const decimal MaximumQuantity = 1_000_000;

    public static string? ParseLoginToken(string body) =>
        Read(body, root =>
            root.TryGetProperty("BearerToken", out var token) && token.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(token.GetString())
                ? token.GetString()
                : null);

    public static KiotVietInvoicePage? ParseList(string body) =>
        Read(body, root =>
        {
            var data = root.GetProperty("data");
            var items = data.GetProperty("items")
                .EnumerateArray()
                .Select(i => new KiotVietInvoiceRef(i.GetProperty("id").GetInt64(), i.GetProperty("status").GetInt32()))
                .ToList();

            return new KiotVietInvoicePage(items, data.GetProperty("total_pages").GetInt32());
        });

    public static KiotVietInvoice? ParseInvoice(string body) =>
        Read(body, root =>
        {
            if (Time(root.GetProperty("PurchaseDate").GetString()) is not { } purchasedAt)
            {
                return null;
            }

            var lines = new List<KiotVietInvoiceLine>();

            foreach (var detail in root.GetProperty("InvoiceDetails").EnumerateArray())
            {
                var quantity = detail.GetProperty("Quantity").GetDecimal();

                if (Math.Abs(quantity) > MaximumQuantity)
                {
                    return null;
                }

                lines.Add(new KiotVietInvoiceLine(
                    detail.GetProperty("ProductCode").GetString() ?? string.Empty,
                    detail.TryGetProperty("ProductName", out var name) ? name.GetString() : null,
                    quantity));
            }

            return new KiotVietInvoice(root.GetProperty("Status").GetInt32(), purchasedAt, lines);
        });

    // A time without an offset is the shop's local time.
    private static DateTime? Time(string? text)
    {
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return null;
        }

        if (parsed.Kind == DateTimeKind.Unspecified)
        {
            return DateTime.SpecifyKind(parsed - StockTime.Offset, DateTimeKind.Utc);
        }

        return DateTimeOffset.Parse(text!, CultureInfo.InvariantCulture).UtcDateTime;
    }

    private static T? Read<T>(string body, Func<JsonElement, T?> read)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            return document.RootElement.ValueKind == JsonValueKind.Object ? read(document.RootElement) : null;
        }
        catch (Exception exception) when (exception is JsonException
            or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            return null;
        }
    }
}
