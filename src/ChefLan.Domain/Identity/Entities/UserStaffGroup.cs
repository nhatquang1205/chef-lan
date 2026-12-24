namespace ChefLan.Domain.Identity.Entities;

public class UserStaffGroup
{
    public long UserId { get; set; }

    public long GroupId { get; set; }

    public User? User { get; set; }

    public StaffGroup? Group { get; set; }
}
