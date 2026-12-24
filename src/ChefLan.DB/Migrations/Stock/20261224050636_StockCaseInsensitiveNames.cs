using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class StockCaseInsensitiveNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_shifts_name",
                schema: "stock",
                table: "shifts");

            migrationBuilder.DropIndex(
                name: "uq_product_categories_name",
                schema: "stock",
                table: "product_categories");

            // Not in the EF model (an index on an expression); see the two configurations.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX uq_product_categories_name ON stock.product_categories (lower(name)) WHERE is_deleted = false;
                CREATE UNIQUE INDEX uq_shifts_name ON stock.shifts (lower(name)) WHERE is_deleted = false;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX stock.uq_product_categories_name;
                DROP INDEX stock.uq_shifts_name;
                """);

            migrationBuilder.CreateIndex(
                name: "uq_shifts_name",
                schema: "stock",
                table: "shifts",
                column: "name",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "uq_product_categories_name",
                schema: "stock",
                table: "product_categories",
                column: "name",
                unique: true,
                filter: "is_deleted = false");
        }
    }
}
