using ChefLan.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Identity;

public sealed class StaffGroupPermissionConfiguration : IEntityTypeConfiguration<StaffGroupPermission>
{
    public void Configure(EntityTypeBuilder<StaffGroupPermission> builder)
    {
        builder.ToTable("staff_group_permissions", ChefLanSchemas.Identity);

        builder.HasKey(x => new { x.GroupId, x.PermissionCode }).HasName("pk_staff_group_permissions");

        builder.Property(x => x.PermissionCode).HasMaxLength(60);

        builder.HasOne(x => x.Group)
            .WithMany(g => g.Permissions)
            .HasForeignKey(x => x.GroupId)
            .HasConstraintName("fk_staff_group_permissions_staff_groups_group_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Permission)
            .WithMany()
            .HasForeignKey(x => x.PermissionCode)
            .HasConstraintName("fk_staff_group_permissions_permissions_permission_code")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.PermissionCode)
            .HasDatabaseName("ix_staff_group_permissions_permission_code");
    }
}
