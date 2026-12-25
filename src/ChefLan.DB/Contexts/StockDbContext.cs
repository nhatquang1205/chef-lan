using ChefLan.DB.Configurations.Stock;
using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.DB.Contexts;

/// <summary>Owns the stock schema, with its own migrations history table in it.</summary>
public sealed class StockDbContext(DbContextOptions<StockDbContext> options) : DbContext(options)
{
    public const string ProductCodeSequence = "product_code_seq";

    internal static readonly string ConfigurationsNamespace = typeof(ProductConfiguration).Namespace!;

    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<ShiftSession> ShiftSessions => Set<ShiftSession>();

    public DbSet<ShiftSessionLine> ShiftSessionLines => Set<ShiftSessionLine>();

    public DbSet<Batch> Batches => Set<Batch>();

    public DbSet<WasteEntry> WasteEntries => Set<WasteEntry>();

    public DbSet<KiotVietCountedInvoice> KiotVietCountedInvoices => Set<KiotVietCountedInvoice>();

    public DbSet<KiotVietDailySale> KiotVietDailySales => Set<KiotVietDailySale>();

    public DbSet<KiotVietSessionSale> KiotVietSessionSales => Set<KiotVietSessionSale>();

    public DbSet<KiotVietSyncState> KiotVietSyncStates => Set<KiotVietSyncState>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(ChefLanSchemas.Stock);

        modelBuilder.HasSequence<long>(ProductCodeSequence, ChefLanSchemas.Stock);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(StockDbContext).Assembly,
            type => type.Namespace == ConfigurationsNamespace);

        base.OnModelCreating(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // VND has no minor unit.
        configurationBuilder.Properties<decimal>().HavePrecision(12, 0);

        // UTC only, everywhere.
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamptz");

        base.ConfigureConventions(configurationBuilder);
    }
}
