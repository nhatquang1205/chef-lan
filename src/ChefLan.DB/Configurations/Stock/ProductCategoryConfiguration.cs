using ChefLan.Domain.Stock.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChefLan.DB.Configurations.Stock;

public sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("product_categories", ChefLanSchemas.Stock);

        builder.HasKey(c => c.Id).HasName("pk_product_categories");

        builder.Property(c => c.Id).UseIdentityByDefaultColumn();

        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();

        builder.Property(c => c.SortOrder).HasDefaultValue(0);

        builder.Property(c => c.TrackStockOnImport).HasDefaultValue(false);

        builder.Property(c => c.IsDeleted).HasDefaultValue(false);

        // Unique on lower(name) where not deleted (uq_product_categories_name): EF cannot express an index on an
        // expression, so it is created in migration StockCaseInsensitiveNames. Names compare case-insensitively.

        builder.HasQueryFilter(c => !c.IsDeleted);
    }
}
