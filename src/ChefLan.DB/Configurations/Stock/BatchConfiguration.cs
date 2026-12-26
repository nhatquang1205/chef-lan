using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class BatchConfiguration : IEntityTypeConfiguration<Batch>
{
    public void Configure(EntityTypeBuilder<Batch> builder)
    {
        builder.ToTable("batches", ChefLanSchemas.Stock, t =>
        {
            t.HasCheckConstraint("ck_batches_quantity_positive", "quantity > 0");
            t.HasCheckConstraint(
                "ck_batches_approved_quantity_non_negative",
                "approved_quantity IS NULL OR approved_quantity >= 0");
            t.HasCheckConstraint("ck_batches_status", "status IN (1, 2)");
            t.HasCheckConstraint(
                "ck_batches_approved_has_session",
                "(status = 2 AND session_id IS NOT NULL AND approved_quantity IS NOT NULL) "
                + "OR (status = 1 AND session_id IS NULL AND approved_quantity IS NULL)");
        });

        builder.HasKey(b => b.Id).HasName("pk_batches");

        builder.Property(b => b.Id).UseIdentityByDefaultColumn();

        builder.Property(b => b.ProductCode).HasMaxLength(40).IsRequired();

        builder.Property(b => b.ProductName).HasMaxLength(200).IsRequired();

        builder.Property(b => b.Unit).HasMaxLength(30).IsRequired();

        builder.Property(b => b.Quantity).HasPrecision(12, 3);

        builder.Property(b => b.ApprovedQuantity).HasPrecision(12, 3);

        builder.Property(b => b.Note).HasMaxLength(500);

        builder.Property(b => b.Status).HasConversion<int>().HasComment("1=Pending, 2=Approved");

        builder.Property(b => b.ApprovedByName).HasMaxLength(320);

        builder.Property(b => b.EnteredByName).HasMaxLength(320).IsRequired();

        builder.Property(b => b.RowVersion).IsRowVersion();

        builder.HasOne(b => b.Session)
            .WithMany()
            .HasForeignKey(b => b.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(b => b.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(b => b.Status).HasDatabaseName("ix_batches_status");

        builder.HasIndex(b => b.SessionId).HasDatabaseName("ix_batches_session_id");

        builder.HasIndex(b => b.ProductId).HasDatabaseName("ix_batches_product_id");
    }
}
