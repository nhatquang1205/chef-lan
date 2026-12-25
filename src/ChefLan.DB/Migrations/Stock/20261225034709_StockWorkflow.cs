using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class StockWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shift_sessions",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    shift_id = table.Column<long>(type: "bigint", nullable: false),
                    shift_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    shift_start_time = table.Column<TimeOnly>(type: "time", nullable: false),
                    shift_end_time = table.Column<TimeOnly>(type: "time", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false, comment: "1=Open, 2=Closed, 3=Locked"),
                    sales_source = table.Column<int>(type: "integer", nullable: false, comment: "1=Manual"),
                    previous_session_id = table.Column<long>(type: "bigint", nullable: true),
                    approved_batch_count = table.Column<int>(type: "integer", nullable: false),
                    opened_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    opened_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    opened_by_name = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    closed_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    closed_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    closed_by_name = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    locked_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    locked_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    locked_by_name = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    updated_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift_sessions", x => x.id);
                    table.CheckConstraint("ck_shift_sessions_sales_source", "sales_source IN (1)");
                    table.CheckConstraint("ck_shift_sessions_status", "status IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "fk_shift_sessions_shift_sessions_previous_session_id",
                        column: x => x.previous_session_id,
                        principalSchema: "stock",
                        principalTable: "shift_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_shift_sessions_shifts_shift_id",
                        column: x => x.shift_id,
                        principalSchema: "stock",
                        principalTable: "shifts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "batches",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    product_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false, comment: "1=Pending, 2=Approved"),
                    session_id = table.Column<long>(type: "bigint", nullable: true),
                    approved_quantity = table.Column<int>(type: "integer", nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    approved_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    approved_by_name = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    entered_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    entered_by_name = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    updated_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_batches", x => x.id);
                    table.CheckConstraint("ck_batches_approved_has_session", "(status = 2 AND session_id IS NOT NULL AND approved_quantity IS NOT NULL) OR (status = 1 AND session_id IS NULL AND approved_quantity IS NULL)");
                    table.CheckConstraint("ck_batches_approved_quantity_non_negative", "approved_quantity IS NULL OR approved_quantity >= 0");
                    table.CheckConstraint("ck_batches_quantity_positive", "quantity >= 1");
                    table.CheckConstraint("ck_batches_status", "status IN (1, 2)");
                    table.ForeignKey(
                        name: "fk_batches_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "stock",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_batches_shift_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "stock",
                        principalTable: "shift_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "shift_session_lines",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    session_id = table.Column<long>(type: "bigint", nullable: false),
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    product_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    opening = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    produced = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    sold = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    waste = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    expected = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    counted = table.Column<int>(type: "integer", nullable: true),
                    handover_counted = table.Column<int>(type: "integer", nullable: true),
                    final_counted = table.Column<int>(type: "integer", nullable: true),
                    variance = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift_session_lines", x => x.id);
                    table.CheckConstraint("ck_shift_session_lines_counted", "counted IS NULL OR counted >= 0");
                    table.CheckConstraint("ck_shift_session_lines_final_counted", "final_counted IS NULL OR final_counted >= 0");
                    table.CheckConstraint("ck_shift_session_lines_handover_counted", "handover_counted IS NULL OR handover_counted >= 0");
                    table.CheckConstraint("ck_shift_session_lines_opening", "opening >= 0");
                    table.CheckConstraint("ck_shift_session_lines_produced", "produced >= 0");
                    table.CheckConstraint("ck_shift_session_lines_sold", "sold >= 0");
                    table.CheckConstraint("ck_shift_session_lines_waste", "waste >= 0");
                    table.ForeignKey(
                        name: "fk_shift_session_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "stock",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_shift_session_lines_shift_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "stock",
                        principalTable: "shift_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "waste_entries",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    session_id = table.Column<long>(type: "bigint", nullable: false),
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    product_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<int>(type: "integer", nullable: false, comment: "1=Expired, 2=Damaged, 3=Other"),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    updated_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_waste_entries", x => x.id);
                    table.CheckConstraint("ck_waste_entries_quantity_positive", "quantity >= 1");
                    table.CheckConstraint("ck_waste_entries_reason", "reason IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "fk_waste_entries_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "stock",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_waste_entries_shift_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "stock",
                        principalTable: "shift_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_batches_product_id",
                schema: "stock",
                table: "batches",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_batches_session_id",
                schema: "stock",
                table: "batches",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_batches_status",
                schema: "stock",
                table: "batches",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_shift_session_lines_product_id",
                schema: "stock",
                table: "shift_session_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "uq_shift_session_lines_session_id_product_id",
                schema: "stock",
                table: "shift_session_lines",
                columns: new[] { "session_id", "product_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shift_sessions_shift_id",
                schema: "stock",
                table: "shift_sessions",
                column: "shift_id");

            migrationBuilder.CreateIndex(
                name: "uq_shift_sessions_business_date_shift_id",
                schema: "stock",
                table: "shift_sessions",
                columns: new[] { "business_date", "shift_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_shift_sessions_previous_session_id",
                schema: "stock",
                table: "shift_sessions",
                column: "previous_session_id",
                unique: true,
                filter: "previous_session_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_waste_entries_product_id",
                schema: "stock",
                table: "waste_entries",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_waste_entries_session_id",
                schema: "stock",
                table: "waste_entries",
                column: "session_id");

            // Not in the EF model (an index on a constant): at most one session that is not locked.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX uq_shift_sessions_one_unlocked ON stock.shift_sessions ((true)) WHERE status <> 3;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "batches",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "shift_session_lines",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "waste_entries",
                schema: "stock");

            migrationBuilder.DropTable(
                name: "shift_sessions",
                schema: "stock");
        }
    }
}
