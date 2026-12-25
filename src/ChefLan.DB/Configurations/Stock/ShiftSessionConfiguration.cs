using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class ShiftSessionConfiguration : IEntityTypeConfiguration<ShiftSession>
{
    public void Configure(EntityTypeBuilder<ShiftSession> builder)
    {
        builder.ToTable("shift_sessions", ChefLanSchemas.Stock, t =>
        {
            t.HasCheckConstraint("ck_shift_sessions_status", "status IN (1, 2, 3)");
            t.HasCheckConstraint("ck_shift_sessions_sales_source", "sales_source IN (1)");
        });

        builder.HasKey(s => s.Id).HasName("pk_shift_sessions");

        builder.Property(s => s.Id).UseIdentityByDefaultColumn();

        builder.Property(s => s.ShiftName).HasMaxLength(200).IsRequired();

        builder.Property(s => s.ShiftStartTime).HasColumnType("time");

        builder.Property(s => s.ShiftEndTime).HasColumnType("time");

        builder.Property(s => s.Status).HasConversion<int>().HasComment("1=Open, 2=Closed, 3=Locked");

        builder.Property(s => s.SalesSource).HasConversion<int>().HasComment("1=Manual");

        builder.Property(s => s.OpenedByName).HasMaxLength(320).IsRequired();

        builder.Property(s => s.ClosedByName).HasMaxLength(320);

        builder.Property(s => s.LockedByName).HasMaxLength(320);

        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasOne<Shift>()
            .WithMany()
            .HasForeignKey(s => s.ShiftId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ShiftSession>()
            .WithMany()
            .HasForeignKey(s => s.PreviousSessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.BusinessDate, s.ShiftId })
            .HasDatabaseName("uq_shift_sessions_business_date_shift_id")
            .IsUnique();

        builder.HasIndex(s => s.PreviousSessionId)
            .HasDatabaseName("uq_shift_sessions_previous_session_id")
            .IsUnique()
            .HasFilter("previous_session_id IS NOT NULL");

        builder.HasIndex(s => s.ShiftId).HasDatabaseName("ix_shift_sessions_shift_id");

        // At most one session that is not locked: uq_shift_sessions_one_unlocked, a partial unique index on a
        // constant, which EF cannot express. Created in migration StockWorkflow.
    }
}
