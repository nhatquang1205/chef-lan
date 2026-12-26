using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class KiotVietDailySaleConfiguration : IEntityTypeConfiguration<KiotVietDailySale>
{
    public void Configure(EntityTypeBuilder<KiotVietDailySale> builder)
    {
        builder.ToTable("kiotviet_daily_sales", ChefLanSchemas.Stock, t =>
            t.HasCheckConstraint("ck_kiotviet_daily_sales_quantity", "quantity >= 0"));

        builder.HasKey(s => new { s.BusinessDate, s.KiotVietCode }).HasName("pk_kiotviet_daily_sales");

        // Explicit name: the snake_case convention would give kiot_viet_code.
        builder.Property(s => s.KiotVietCode).HasColumnName("kiotviet_code").HasMaxLength(100);

        builder.Property(s => s.Quantity).HasPrecision(12, 3);

        builder.Property(s => s.ProductName).HasMaxLength(200).IsRequired();
    }
}
