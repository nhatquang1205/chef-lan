namespace ChefLan.Domain.Identity.Entities;

public class StaffGroupPermission
{
    public long GroupId { get; set; }

    public required string PermissionCode { get; set; }

    public StaffGroup? Group { get; set; }

    public Permission? Permission { get; set; }
}
