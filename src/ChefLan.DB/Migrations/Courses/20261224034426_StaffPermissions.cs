using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ChefLan.DB.Migrations.Courses
{
    /// <inheritdoc />
    public partial class StaffPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "permissions",
                schema: "identity",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    group_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    sort = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permissions", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "staff_groups",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    created_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    updated_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    deleted_by_user_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_groups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "staff_group_permissions",
                schema: "identity",
                columns: table => new
                {
                    group_id = table.Column<long>(type: "bigint", nullable: false),
                    permission_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_group_permissions", x => new { x.group_id, x.permission_code });
                    table.ForeignKey(
                        name: "fk_staff_group_permissions_permissions_permission_code",
                        column: x => x.permission_code,
                        principalSchema: "identity",
                        principalTable: "permissions",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_group_permissions_staff_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "identity",
                        principalTable: "staff_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_staff_groups",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    group_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_staff_groups", x => new { x.user_id, x.group_id });
                    table.ForeignKey(
                        name: "fk_user_staff_groups_staff_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "identity",
                        principalTable: "staff_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_user_staff_groups_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "code", "group_name", "name", "sort" },
                values: new object[,]
                {
                    { "courses.manage", "Khoá học", "Quản lý khoá học", 20 },
                    { "courses.view_all", "Khoá học", "Xem tất cả khoá học trên website", 30 },
                    { "customers.manage", "Khách hàng", "Quản lý khách hàng và ghi danh", 40 },
                    { "orders.manage", "Đơn hàng", "Quản lý đơn hàng và thanh toán", 50 },
                    { "staff.manage", "Nhân viên", "Quản lý nhân viên và phân quyền", 10 },
                    { "stock.catalog.manage", "Tồn kho", "Quản lý sản phẩm và ca làm", 60 },
                    { "stock.production.write", "Tồn kho", "Nhập mẻ bánh", 70 },
                    { "stock.reports.read", "Tồn kho", "Xem báo cáo tồn kho", 90 },
                    { "stock.shift.operate", "Tồn kho", "Duyệt mẻ, chốt ca và bàn giao", 80 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_staff_group_permissions_permission_code",
                schema: "identity",
                table: "staff_group_permissions",
                column: "permission_code");

            migrationBuilder.CreateIndex(
                name: "uq_staff_groups_name",
                schema: "identity",
                table: "staff_groups",
                column: "name",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_user_staff_groups_group_id",
                schema: "identity",
                table: "user_staff_groups",
                column: "group_id");

            // Existing staff keep what they could do before: one group with those permissions, holding all of them.
            migrationBuilder.Sql("""
                INSERT INTO identity.staff_groups (name, created_at, updated_at, is_deleted)
                VALUES ('Quản lý khoá học', now(), now(), false);
                """);

            migrationBuilder.Sql("""
                INSERT INTO identity.staff_group_permissions (group_id, permission_code)
                SELECT g.id, p.code
                FROM identity.staff_groups g
                CROSS JOIN identity.permissions p
                WHERE g.name = 'Quản lý khoá học' AND g.is_deleted = false
                  AND p.code IN ('courses.manage', 'courses.view_all', 'customers.manage', 'orders.manage');
                """);

            // role 2 = Staff. Admins have every permission without a group.
            migrationBuilder.Sql("""
                INSERT INTO identity.user_staff_groups (user_id, group_id)
                SELECT u.id, g.id
                FROM identity.users u
                CROSS JOIN identity.staff_groups g
                WHERE u.role = 2 AND u.is_deleted = false
                  AND g.name = 'Quản lý khoá học' AND g.is_deleted = false;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "staff_group_permissions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_staff_groups",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "permissions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "staff_groups",
                schema: "identity");
        }
    }
}
