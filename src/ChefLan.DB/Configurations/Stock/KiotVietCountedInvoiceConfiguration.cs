using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class KiotVietCountedInvoiceConfiguration : IEntityTypeConfiguration<KiotVietCountedInvoice>
{
    public void Configure(EntityTypeBuilder<KiotVietCountedInvoice> builder)
    {
        builder.ToTable("kiotviet_counted_invoices", ChefLanSchemas.Stock);

        builder.HasKey(i => i.InvoiceId).HasName("pk_kiotviet_counted_invoices");

        builder.Property(i => i.InvoiceId).ValueGeneratedNever();

        builder.Property(i => i.LinesStored).HasDefaultValue(false);

        builder.HasOne<ShiftSession>()
            .WithMany()
            .HasForeignKey(i => i.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(i => i.SessionId).HasDatabaseName("ix_kiotviet_counted_invoices_session_id");

        builder.HasIndex(i => i.PurchasedAt).HasDatabaseName("ix_kiotviet_counted_invoices_purchased_at");
    }
}
