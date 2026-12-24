using ChefLan.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Identity;

public sealed class UserStaffGroupConfiguration : IEntityTypeConfiguration<UserStaffGroup>
{
    public void Configure(EntityTypeBuilder<UserStaffGroup> builder)
    {
        builder.ToTable("user_staff_groups", ChefLanSchemas.Identity);

        builder.HasKey(x => new { x.UserId, x.GroupId }).HasName("pk_user_staff_groups");

        builder.HasOne(x => x.User)
            .WithMany(u => u.Groups)
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("fk_user_staff_groups_users_user_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Group)
            .WithMany(g => g.Members)
            .HasForeignKey(x => x.GroupId)
            .HasConstraintName("fk_user_staff_groups_staff_groups_group_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.GroupId)
            .HasDatabaseName("ix_user_staff_groups_group_id");
    }
}
