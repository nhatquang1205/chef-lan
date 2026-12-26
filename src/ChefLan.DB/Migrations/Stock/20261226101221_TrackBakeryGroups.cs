using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class TrackBakeryGroups : Migration
    {
        // Compared the way the import matches groups (KiotVietImport.Names): trimmed, ignoring case.
        private const string BakeryGroups =
            """
            lower(normalize('Breakfast', NFC)), lower(normalize('Bánh ngọt', NFC)), lower(normalize('Croissant', NFC)),
            lower(normalize('Bánh mì', NFC)), lower(normalize('Bánh mặn', NFC))
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""
                UPDATE stock.product_categories SET track_stock_on_import = true
                 WHERE is_deleted = false AND lower(btrim(normalize(name, NFC))) IN ({BakeryGroups});
                """);

            migrationBuilder.Sql(
                $"""
                UPDATE stock.products p SET track_stock = true
                  FROM stock.product_categories c
                 WHERE p.category_id = c.id AND p.is_deleted = false AND c.is_deleted = false AND p.track_stock = false
                   AND lower(btrim(normalize(c.name, NFC))) IN ({BakeryGroups});
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data only, and the previous values are not known.
        }
    }
}
