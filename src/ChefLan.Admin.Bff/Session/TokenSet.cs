namespace ChefLan.Admin.Bff.Session;

internal sealed record TokenSet(
    string AccessToken,
    DateTimeOffset AccessExpiresAt,
    string RefreshToken,
    DateTimeOffset SessionExpiresAt);
