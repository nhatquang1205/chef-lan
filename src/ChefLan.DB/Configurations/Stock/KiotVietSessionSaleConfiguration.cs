using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class KiotVietSessionSaleConfiguration : IEntityTypeConfiguration<KiotVietSessionSale>
{
    public void Configure(EntityTypeBuilder<KiotVietSessionSale> builder)
    {
        builder.ToTable("kiotviet_session_sales", ChefLanSchemas.Stock, t =>
            t.HasCheckConstraint("ck_kiotviet_session_sales_quantity", "quantity >= 0"));

        builder.HasKey(s => new { s.SessionId, s.KiotVietCode }).HasName("pk_kiotviet_session_sales");

        builder.Property(s => s.KiotVietCode).HasColumnName("kiotviet_code").HasMaxLength(100);

        builder.Property(s => s.Quantity).HasPrecision(12, 3);

        builder.Property(s => s.ProductName).HasMaxLength(200).IsRequired();

        builder.HasOne<ShiftSession>()
            .WithMany()
            .HasForeignKey(s => s.SessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
