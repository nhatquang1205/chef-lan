namespace ChefLan.Admin.Bff.Session;

/// <summary>
/// The visitor, as passed on in the BFF's own calls to the API, so it rate-limits and records the person, not the BFF.
/// Captured up front: a refresh can outlive the request that started it.
/// </summary>
internal sealed record ClientContext(string? Ip, string Scheme, string? UserAgent)
{
    public static ClientContext From(HttpContext context) => new(
        context.Connection.RemoteIpAddress?.ToString(),
        context.Request.Scheme,
        context.Request.Headers.UserAgent.ToString());

    public void ApplyTo(HttpRequestMessage request)
    {
        if (Ip is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", Ip);
        }

        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", Scheme);

        if (!string.IsNullOrEmpty(UserAgent))
        {
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        }
    }
}
