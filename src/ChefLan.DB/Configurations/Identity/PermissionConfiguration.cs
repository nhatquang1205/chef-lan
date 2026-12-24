using ChefLan.Commons.Auth;
using ChefLan.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Identity;

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions", ChefLanSchemas.Identity);

        builder.HasKey(p => p.Code).HasName("pk_permissions");

        builder.Property(p => p.Code).HasMaxLength(60);

        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();

        // "group" is a reserved word and would need quoting in every ad-hoc query.
        builder.Property(p => p.Group).HasColumnName("group_name").HasMaxLength(60).IsRequired();

        builder.HasData(Permissions.All.Select(p => new Permission
        {
            Code = p.Code,
            Name = p.Name,
            Group = p.Group,
            Sort = p.Sort,
        }));
    }
}
