using ChefLan.Domain.Common;

namespace ChefLan.Domain.Identity.Entities;

/// <summary>A named set of permissions that staff accounts are put in.</summary>
public class StaffGroup : AuditableSoftDeletableEntity
{
    public required string Name { get; set; }

    public string? Description { get; set; }

    public ICollection<StaffGroupPermission> Permissions { get; set; } = [];

    public ICollection<UserStaffGroup> Members { get; set; } = [];
}
