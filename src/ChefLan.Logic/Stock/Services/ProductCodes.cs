using System.Globalization;
using System.Text.RegularExpressions;

namespace ChefLan.Logic.Stock.Services;

internal static partial class ProductCodes
{
    /// <summary>Trimmed and upper-cased; null when left empty.</summary>
    public static string? Normalize(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    public static bool IsValid(string normalized) => Pattern().IsMatch(normalized);

    /// <summary>SP000001, the way KiotViet numbers products.</summary>
    public static string Generated(long number) => string.Create(CultureInfo.InvariantCulture, $"SP{number:D6}");

    [GeneratedRegex(@"^[A-Z0-9._-]{1,40}\z")]
    private static partial Regex Pattern();
}
