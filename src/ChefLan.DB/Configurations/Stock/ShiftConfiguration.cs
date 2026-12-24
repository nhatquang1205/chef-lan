using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("shifts", ChefLanSchemas.Stock, t =>
            t.HasCheckConstraint("ck_shifts_end_after_start", "end_time > start_time"));

        builder.HasKey(s => s.Id).HasName("pk_shifts");

        builder.Property(s => s.Id).UseIdentityByDefaultColumn();

        builder.Property(s => s.Name).HasMaxLength(200).IsRequired();

        builder.Property(s => s.StartTime).HasColumnType("time");

        builder.Property(s => s.EndTime).HasColumnType("time");

        builder.Property(s => s.IsDeleted).HasDefaultValue(false);

        // Unique on lower(name) where not deleted (uq_shifts_name): EF cannot express an index on an
        // expression, so it is created in migration StockCaseInsensitiveNames. Names compare case-insensitively.

        builder.HasQueryFilter(s => !s.IsDeleted);
    }
}
