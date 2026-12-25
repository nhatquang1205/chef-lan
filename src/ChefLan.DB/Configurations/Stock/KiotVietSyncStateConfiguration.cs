using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class KiotVietSyncStateConfiguration : IEntityTypeConfiguration<KiotVietSyncState>
{
    public void Configure(EntityTypeBuilder<KiotVietSyncState> builder)
    {
        builder.ToTable("kiotviet_sync_state", ChefLanSchemas.Stock, t =>
            t.HasCheckConstraint("ck_kiotviet_sync_state_single_row", "id = 1"));

        builder.HasKey(s => s.Id).HasName("pk_kiotviet_sync_state");

        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.LastError).HasMaxLength(500);
    }
}
