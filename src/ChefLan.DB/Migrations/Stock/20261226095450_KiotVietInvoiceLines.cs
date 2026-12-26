using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class KiotVietInvoiceLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // kiotviet_daily_sales and kiotviet_session_sales have left the model but are deliberately NOT dropped: the
            // previous release still uses them (rollback). A later migration drops them.
            migrationBuilder.AddColumn<bool>(
                name: "lines_stored",
                schema: "stock",
                table: "kiotviet_counted_invoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "kiotviet_invoice_lines",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    invoice_id = table.Column<long>(type: "bigint", nullable: false),
                    kiotviet_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kiotviet_invoice_lines", x => x.id);
                    table.CheckConstraint("ck_kiotviet_invoice_lines_quantity_positive", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_kiotviet_invoice_lines_kiotviet_counted_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "stock",
                        principalTable: "kiotviet_counted_invoices",
                        principalColumn: "invoice_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kiotviet_invoice_lines_kiotviet_code",
                schema: "stock",
                table: "kiotviet_invoice_lines",
                column: "kiotviet_code");

            migrationBuilder.CreateIndex(
                name: "uq_kiotviet_invoice_lines_invoice_id_kiotviet_code",
                schema: "stock",
                table: "kiotviet_invoice_lines",
                columns: new[] { "invoice_id", "kiotviet_code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kiotviet_invoice_lines",
                schema: "stock");

            migrationBuilder.DropColumn(
                name: "lines_stored",
                schema: "stock",
                table: "kiotviet_counted_invoices");

            // kiotviet_daily_sales and kiotviet_session_sales are not recreated: Up never drops them.
        }
    }
}
