using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class WasteEntryConfiguration : IEntityTypeConfiguration<WasteEntry>
{
    public void Configure(EntityTypeBuilder<WasteEntry> builder)
    {
        builder.ToTable("waste_entries", ChefLanSchemas.Stock, t =>
        {
            t.HasCheckConstraint("ck_waste_entries_quantity_positive", "quantity > 0");
            t.HasCheckConstraint("ck_waste_entries_reason", "reason IN (1, 2, 3)");
        });

        builder.HasKey(w => w.Id).HasName("pk_waste_entries");

        builder.Property(w => w.Id).UseIdentityByDefaultColumn();

        builder.Property(w => w.ProductCode).HasMaxLength(40).IsRequired();

        builder.Property(w => w.ProductName).HasMaxLength(200).IsRequired();

        builder.Property(w => w.Unit).HasMaxLength(30).IsRequired();

        builder.Property(w => w.Quantity).HasPrecision(12, 3);

        builder.Property(w => w.Reason).HasConversion<int>().HasComment("1=Expired, 2=Damaged, 3=Other");

        builder.Property(w => w.Note).HasMaxLength(500);

        builder.HasOne<ShiftSession>()
            .WithMany(s => s.Waste)
            .HasForeignKey(w => w.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(w => w.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(w => w.SessionId).HasDatabaseName("ix_waste_entries_session_id");

        builder.HasIndex(w => w.ProductId).HasDatabaseName("ix_waste_entries_product_id");
    }
}
