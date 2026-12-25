using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class KiotVietImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kiotviet_code",
                schema: "stock",
                table: "products",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "track_stock_on_import",
                schema: "stock",
                table: "product_categories",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "uq_products_kiotviet_code",
                schema: "stock",
                table: "products",
                column: "kiotviet_code",
                unique: true,
                filter: "is_deleted = false AND kiotviet_code IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_products_kiotviet_code",
                schema: "stock",
                table: "products");

            migrationBuilder.DropColumn(
                name: "kiotviet_code",
                schema: "stock",
                table: "products");

            migrationBuilder.DropColumn(
                name: "track_stock_on_import",
                schema: "stock",
                table: "product_categories");
        }
    }
}
