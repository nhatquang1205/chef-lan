using ChefLan.Domain.Identity.Entities;
using ChefLan.Logic.Identity.Contracts;
using ChefLan.Logic.Identity.Services;

namespace ChefLan.Logic.Identity.Mapping;

internal static class StaffMappings
{
    public static StaffResponse ToResponse(this User user, IReadOnlyList<string> permissions) => new(
        user.Id,
        user.Email,
        user.DisplayName,
        user.Role.ToString(),
        user.JobTitle,
        user.MustChangePassword,
        permissions);

    public static StaffAdminResponse ToAdminResponse(this User user) => new(
        user.Id,
        user.Email,
        user.DisplayName,
        user.JobTitle,
        user.Role,
        user.IsActive,
        user.MustChangePassword,
        user.LastLoginAt,
        user.Groups
            .Where(m => m.Group is { IsDeleted: false })
            .Select(m => new StaffGroupSummary(m.GroupId, m.Group!.Name))
            .OrderBy(g => g.Name)
            .ToList());

    public static StaffGroupResponse ToResponse(this StaffGroup group) => new(
        group.Id,
        group.Name,
        group.Description,
        EffectivePermissions.InCatalogOrder(group.Permissions.Select(p => p.PermissionCode).ToHashSet()));
}
