namespace ChefLan.Commons.Auth;

public static class ChefLanPolicies
{
    /// <summary>Internal scheme, Staff actor, Admin role.</summary>
    public const string AdminOnly = "AdminOnly";

    /// <summary>
    /// Internal scheme, Staff actor, Admin or Staff role. Only for what EVERY staff member may do (own profile,
    /// password, logout); everything else names a permission from <see cref="Permissions"/>.
    /// </summary>
    public const string StaffOrAdmin = "StaffOrAdmin";

    /// <summary>
    /// EITHER scheme, Staff or Customer actor. For the shared account endpoints (/auth/logout, /me)
    /// where an admin signed in through the customer entry point must also be recognised. The tokens
    /// stay separate (own key, audience, act claim); only the entry point is shared.
    /// </summary>
    public const string AnyUser = "AnyUser";

    /// <summary>Internal scheme, Staff actor, Admin or any stock.* permission. For reading the stock catalog.</summary>
    public const string StockAccess = "StockAccess";

    /// <summary>
    /// Internal scheme, Staff actor, Admin or either courses.manage or stock.catalog.manage. For image uploads.
    /// </summary>
    public const string ImageUpload = "ImageUpload";

    /// <summary>Customer scheme, Customer actor.</summary>
    public const string CustomerOnly = "CustomerOnly";
}
