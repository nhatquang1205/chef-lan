using ChefLan.Commons.Auth;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Identity.Entities;

namespace ChefLan.Logic.Identity.Services;

internal static class EffectivePermissions
{
    /// <summary>Admin: the whole catalog. Staff: the union of their live groups. In catalog order.</summary>
    public static IReadOnlyList<string> Of(UserRole role, IEnumerable<StaffGroup> groups)
    {
        if (role == UserRole.Admin)
        {
            return Permissions.All.Select(p => p.Code).ToList();
        }

        var granted = groups
            .Where(g => !g.IsDeleted)
            .SelectMany(g => g.Permissions)
            .Select(p => p.PermissionCode)
            .ToHashSet();

        return InCatalogOrder(granted);
    }

    public static IReadOnlyList<string> InCatalogOrder(IReadOnlySet<string> codes) =>
        Permissions.All.Select(p => p.Code).Where(codes.Contains).ToList();
}
