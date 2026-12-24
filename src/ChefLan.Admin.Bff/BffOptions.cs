namespace ChefLan.Admin.Bff;

internal sealed class BffOptions
{
    public const string SectionName = "Bff";

    public string CoursesApiBaseUrl { get; set; } = "";

    public string StockApiBaseUrl { get; set; } = "";

    public string DataProtectionKeysPath { get; set; } = "";

    public string[] AllowedOrigins { get; set; } = [];

    public int RefreshSkewSeconds { get; set; } = 60;

    // The API does not say when a refresh token expires: keep this equal to its Jwt:Internal:RefreshTokenDays.
    public int SessionLifetimeHours { get; set; } = 24;

    public TimeSpan RefreshSkew => TimeSpan.FromSeconds(RefreshSkewSeconds);

    public TimeSpan SessionLifetime => TimeSpan.FromHours(SessionLifetimeHours);

    public void Validate()
    {
        RequireUrl(CoursesApiBaseUrl, nameof(CoursesApiBaseUrl));
        RequireUrl(StockApiBaseUrl, nameof(StockApiBaseUrl));

        if (string.IsNullOrWhiteSpace(DataProtectionKeysPath))
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(DataProtectionKeysPath)} is required.");
        }
    }

    private static void RequireUrl(string value, string name)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"{SectionName}:{name} must be an absolute http(s) URL.");
        }
    }
}
