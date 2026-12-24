namespace ChefLan.Admin.Bff.Proxy;

/// <summary>What the admin app must not reach through this door.</summary>
internal static class BlockedPaths
{
    private static readonly PathString StaffAuth = "/api/v1/admins/auth";
    private static readonly PathString CustomerAuth = "/api/v1/auth";
    private static readonly PathString Payments = "/api/v1/payments";

    public static bool IsBlocked(PathString path)
    {
        var value = path.Value ?? "";

        // The path is already decoded once. A '%' or '\' left in it can be decoded or normalised again on the way
        // upstream (%2561uth, %252e%252e) and arrive as a path this check never saw. No real route needs either.
        if (value.Contains('%') || value.Contains('\\') || value.Contains("//", StringComparison.Ordinal)
            || value.Split('/').Any(s => s is "." or ".."))
        {
            return true;
        }

        if (path.StartsWithSegments(StaffAuth))
        {
            return !IsChangePassword(path);
        }

        return path.StartsWithSegments(CustomerAuth) || path.StartsWithSegments(Payments);
    }

    /// <summary>The one auth endpoint that goes through: it needs the session, and ends it.</summary>
    public static bool IsChangePassword(PathString path) =>
        string.Equals(
            path.Value?.TrimEnd('/'), "/api/v1/admins/auth/change-password", StringComparison.OrdinalIgnoreCase);
}
