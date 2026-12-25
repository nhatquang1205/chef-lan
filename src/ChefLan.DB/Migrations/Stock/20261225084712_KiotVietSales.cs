using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class KiotVietSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kiotviet_counted_invoices",
                schema: "stock",
                columns: table => new
                {
                    invoice_id = table.Column<long>(type: "bigint", nullable: false),
                    purchased_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    session_id = table.Column<long>(type: "bigint", nullable: true),
                    counted_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    cancelled_at = table.Column<DateTime>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kiotviet_counted_invoices", x => x.invoice_id);
                    table.ForeignKey(
                        name: "fk_kiotviet_counted_invoices_shift_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "stock",
                        principalTable: "shift_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kiotviet_daily_sales",
                schema: "stock",
                columns: table => new
                {
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    kiotviet_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kiotviet_daily_sales", x => new { x.business_date, x.kiotviet_code });
                    table.CheckConstraint("ck_kiotviet_daily_sales_quantity", "quantity >= 0");
                });

            migrationBuilder.CreateTable(
                name: "kiotviet_session_sales",
                schema: "stock",
                columns: table => new
                {
                    session_id = table.Column<long>(type: "bigint", nullable: false),
                    kiotviet_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kiotviet_session_sales", x => new { x.session_id, x.kiotviet_code });
                    table.CheckConstraint("ck_kiotviet_session_sales_quantity", "quantity >= 0");
                    table.ForeignKey(
                        name: "fk_kiotviet_session_sales_shift_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "stock",
                        principalTable: "shift_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kiotviet_sync_state",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    last_success_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    last_failure_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    failing_since = table.Column<DateTime>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kiotviet_sync_state", x => x.id);
                    table.CheckConstraint("ck_kiotviet_sync_state_single_row", "id = 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_kiotviet_counted_invoices_purchased_at",
                schema: "stock",
                table: "kiotviet_counted_invoices",
                column: "purchased_at");

            migrationBuilder.CreateIndex(
                name: "ix_kiotviet_counted_invoices_session_id",
                schema: "stock",
                table: "kiotviet_counted_invoices",
                column: "session_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kiotviet_counted_invoices",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "kiotviet_daily_sales",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "kiotviet_session_sales",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "kiotviet_sync_state",
                schema: "stock");
        }
    }
}
