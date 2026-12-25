using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", ChefLanSchemas.Stock, t =>
        {
            t.HasCheckConstraint("ck_products_sale_price_non_negative", "sale_price_vnd >= 0");
            t.HasCheckConstraint(
                "ck_products_shelf_life_positive",
                "shelf_life_days IS NULL OR shelf_life_days > 0");
        });

        builder.HasKey(p => p.Id).HasName("pk_products");

        builder.Property(p => p.Id).UseIdentityByDefaultColumn();

        builder.Property(p => p.Code).HasMaxLength(40).IsRequired();

        // Explicit name: the snake_case convention would give kiot_viet_code.
        builder.Property(p => p.KiotVietCode).HasColumnName("kiotviet_code").HasMaxLength(40);

        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();

        builder.Property(p => p.Unit).HasMaxLength(30).IsRequired();

        builder.Property(p => p.ImageUrl).HasMaxLength(1000);

        builder.Property(p => p.SalePriceVnd).HasPrecision(12, 0);

        builder.Property(p => p.ShelfLifeDays).HasComment("NULL means no shelf life is tracked");

        // The sentinel makes EF send false instead of letting the column default replace it.
        builder.Property(p => p.TrackStock).HasDefaultValue(true).HasSentinel(true);

        builder.Property(p => p.IsDeleted).HasDefaultValue(false);

        builder.HasOne(p => p.Category)
            .WithMany()
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.Code)
            .HasDatabaseName("uq_products_code")
            .IsUnique()
            .HasFilter("is_deleted = false");

        builder.HasIndex(p => p.KiotVietCode)
            .HasDatabaseName("uq_products_kiotviet_code")
            .IsUnique()
            .HasFilter("is_deleted = false AND kiotviet_code IS NOT NULL");

        builder.HasIndex(p => p.CategoryId).HasDatabaseName("ix_products_category_id");

        builder.HasQueryFilter(p => !p.IsDeleted);
    }
}
