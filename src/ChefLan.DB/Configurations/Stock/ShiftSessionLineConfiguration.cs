using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class ShiftSessionLineConfiguration : IEntityTypeConfiguration<ShiftSessionLine>
{
    public void Configure(EntityTypeBuilder<ShiftSessionLine> builder)
    {
        builder.ToTable("shift_session_lines", ChefLanSchemas.Stock, t =>
        {
            t.HasCheckConstraint("ck_shift_session_lines_opening", "opening >= 0");
            t.HasCheckConstraint("ck_shift_session_lines_produced", "produced >= 0");
            t.HasCheckConstraint("ck_shift_session_lines_sold", "sold >= 0");
            t.HasCheckConstraint("ck_shift_session_lines_waste", "waste >= 0");
            t.HasCheckConstraint("ck_shift_session_lines_counted", "counted IS NULL OR counted >= 0");
            t.HasCheckConstraint(
                "ck_shift_session_lines_handover_counted",
                "handover_counted IS NULL OR handover_counted >= 0");
            t.HasCheckConstraint("ck_shift_session_lines_final_counted", "final_counted IS NULL OR final_counted >= 0");
        });

        builder.HasKey(l => l.Id).HasName("pk_shift_session_lines");

        builder.Property(l => l.Id).UseIdentityByDefaultColumn();

        builder.Property(l => l.ProductCode).HasMaxLength(40).IsRequired();

        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();

        builder.Property(l => l.Unit).HasMaxLength(30).IsRequired();

        builder.Property(l => l.Opening).HasDefaultValue(0);

        builder.Property(l => l.Produced).HasDefaultValue(0);

        builder.Property(l => l.Sold).HasDefaultValue(0);

        builder.Property(l => l.Waste).HasDefaultValue(0);

        builder.Property(l => l.Expected).HasDefaultValue(0);

        builder.HasOne<ShiftSession>()
            .WithMany(s => s.Lines)
            .HasForeignKey(l => l.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.SessionId, l.ProductId })
            .HasDatabaseName("uq_shift_session_lines_session_id_product_id")
            .IsUnique();

        builder.HasIndex(l => l.ProductId).HasDatabaseName("ix_shift_session_lines_product_id");
    }
}
