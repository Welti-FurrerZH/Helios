using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MembershipDepartmentAndApprovalLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "department_id",
                schema: "system_admin",
                table: "memberships",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "approval_limits",
                schema: "system_admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    module = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approval_limits", x => x.id);
                    table.CheckConstraint("ck_approval_limits_amount", "amount >= 0");
                    table.ForeignKey(
                        name: "fk_approval_limits_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "system_admin",
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_approval_limits_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "system_admin",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_memberships_department_id",
                schema: "system_admin",
                table: "memberships",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_memberships_tenant_id_department_id",
                schema: "system_admin",
                table: "memberships",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_approval_limits_department_id",
                schema: "system_admin",
                table: "approval_limits",
                column: "department_id");

            migrationBuilder.CreateIndex(
                name: "ix_approval_limits_tenant_id_department_id",
                schema: "system_admin",
                table: "approval_limits",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_approval_limits_tenant_id_legacy_id",
                schema: "system_admin",
                table: "approval_limits",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_approval_limits_tenant_module_user_department",
                schema: "system_admin",
                table: "approval_limits",
                columns: new[] { "tenant_id", "module", "user_id", "department_id" },
                unique: true,
                filter: "is_deleted = false AND department_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_approval_limits_tenant_module_user_without_department",
                schema: "system_admin",
                table: "approval_limits",
                columns: new[] { "tenant_id", "module", "user_id" },
                unique: true,
                filter: "is_deleted = false AND department_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_approval_limits_user_id",
                schema: "system_admin",
                table: "approval_limits",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_memberships_departments_department_id",
                schema: "system_admin",
                table: "memberships",
                column: "department_id",
                principalSchema: "system_admin",
                principalTable: "departments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_memberships_departments_department_id",
                schema: "system_admin",
                table: "memberships");

            migrationBuilder.DropTable(
                name: "approval_limits",
                schema: "system_admin");

            migrationBuilder.DropIndex(
                name: "ix_memberships_department_id",
                schema: "system_admin",
                table: "memberships");

            migrationBuilder.DropIndex(
                name: "ix_memberships_tenant_id_department_id",
                schema: "system_admin",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "department_id",
                schema: "system_admin",
                table: "memberships");
        }
    }
}
