using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChefLan.DB.Migrations.Stock
{
    /// <inheritdoc />
    public partial class FractionalQuantities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_waste_entries_quantity_positive",
                schema: "stock",
                table: "waste_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_batches_quantity_positive",
                schema: "stock",
                table: "batches");

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                schema: "stock",
                table: "waste_entries",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "waste",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "variance",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "sold",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "produced",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "opening",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "handover_counted",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "final_counted",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "expected",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "counted",
                schema: "stock",
                table: "shift_session_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                schema: "stock",
                table: "kiotviet_session_sales",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                schema: "stock",
                table: "kiotviet_daily_sales",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "quantity",
                schema: "stock",
                table: "batches",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<decimal>(
                name: "approved_quantity",
                schema: "stock",
                table: "batches",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_waste_entries_quantity_positive",
                schema: "stock",
                table: "waste_entries",
                sql: "quantity > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_batches_quantity_positive",
                schema: "stock",
                table: "batches",
                sql: "quantity > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_waste_entries_quantity_positive",
                schema: "stock",
                table: "waste_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_batches_quantity_positive",
                schema: "stock",
                table: "batches");

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                schema: "stock",
                table: "waste_entries",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "waste",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "variance",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "sold",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "produced",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "opening",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "handover_counted",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "final_counted",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "expected",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldDefaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "counted",
                schema: "stock",
                table: "shift_session_lines",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                schema: "stock",
                table: "kiotviet_session_sales",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                schema: "stock",
                table: "kiotviet_daily_sales",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "quantity",
                schema: "stock",
                table: "batches",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3);

            migrationBuilder.AlterColumn<int>(
                name: "approved_quantity",
                schema: "stock",
                table: "batches",
                type: "integer",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,3)",
                oldPrecision: 12,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_waste_entries_quantity_positive",
                schema: "stock",
                table: "waste_entries",
                sql: "quantity >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_batches_quantity_positive",
                schema: "stock",
                table: "batches",
                sql: "quantity >= 1");
        }
    }
}
