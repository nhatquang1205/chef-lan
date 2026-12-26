using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class KiotVietInvoiceLineConfiguration : IEntityTypeConfiguration<KiotVietInvoiceLine>
{
    public void Configure(EntityTypeBuilder<KiotVietInvoiceLine> builder)
    {
        builder.ToTable("kiotviet_invoice_lines", ChefLanSchemas.Stock, t =>
            t.HasCheckConstraint("ck_kiotviet_invoice_lines_quantity_positive", "quantity > 0"));

        builder.HasKey(l => l.Id).HasName("pk_kiotviet_invoice_lines");

        // Explicit name: the snake_case convention would give kiot_viet_code.
        builder.Property(l => l.KiotVietCode).HasColumnName("kiotviet_code").HasMaxLength(100).IsRequired();

        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();

        builder.Property(l => l.Quantity).HasPrecision(12, 3);

        builder.HasOne<KiotVietCountedInvoice>()
            .WithMany()
            .HasForeignKey(l => l.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(l => new { l.InvoiceId, l.KiotVietCode })
            .IsUnique()
            .HasDatabaseName("uq_kiotviet_invoice_lines_invoice_id_kiotviet_code");

        builder.HasIndex(l => l.KiotVietCode).HasDatabaseName("ix_kiotviet_invoice_lines_kiotviet_code");
    }
}
