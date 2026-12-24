namespace ChefLan.Admin.Bff.Security;

/// <summary>
/// CSRF defence next to SameSite=Strict: anything that is not a GET or HEAD must come from one of our own pages.
/// Browsers send Origin on every such request. An empty list refuses them all.
/// </summary>
internal sealed class OriginCheck(IEnumerable<string> allowedOrigins)
{
    private readonly HashSet<string> _allowed = new(
        allowedOrigins.Select(o => o.Trim().TrimEnd('/')), StringComparer.OrdinalIgnoreCase);

    public bool IsAllowed(string method, IReadOnlyList<string?> origin) =>
        HttpMethods.IsGet(method)
        || HttpMethods.IsHead(method)
        || (origin is [{ } single] && _allowed.Contains(single));
}
