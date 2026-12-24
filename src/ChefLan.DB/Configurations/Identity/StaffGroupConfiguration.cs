using ChefLan.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Identity;

public sealed class StaffGroupConfiguration : IEntityTypeConfiguration<StaffGroup>
{
    public void Configure(EntityTypeBuilder<StaffGroup> builder)
    {
        builder.ToTable("staff_groups", ChefLanSchemas.Identity);

        builder.HasKey(g => g.Id).HasName("pk_staff_groups");

        builder.Property(g => g.Id).UseIdentityByDefaultColumn();

        builder.Property(g => g.Name).HasMaxLength(120).IsRequired();

        builder.Property(g => g.Description).HasMaxLength(500);

        builder.Property(g => g.IsDeleted).HasDefaultValue(false);

        builder.HasIndex(g => g.Name)
            .HasDatabaseName("uq_staff_groups_name")
            .IsUnique()
            .HasFilter("is_deleted = false");

        builder.HasQueryFilter(g => !g.IsDeleted);
    }
}
