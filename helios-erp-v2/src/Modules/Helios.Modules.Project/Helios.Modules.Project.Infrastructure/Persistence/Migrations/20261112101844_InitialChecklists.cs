using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialChecklists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "project");

            migrationBuilder.CreateTable(
                name: "checklists",
                schema: "project",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_project = table.Column<bool>(type: "boolean", nullable: false),
                    is_serial_invoice = table.Column<bool>(type: "boolean", nullable: false),
                    is_preliminary_payment = table.Column<bool>(type: "boolean", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_checklists", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "checklist_steps",
                schema: "project",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    order_status = table.Column<int>(type: "integer", nullable: false),
                    context_type = table.Column<int>(type: "integer", nullable: false),
                    reference_context_type = table.Column<int>(type: "integer", nullable: false),
                    text_document_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    is_user_input = table.Column<bool>(type: "boolean", nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false),
                    is_multiple_use = table.Column<bool>(type: "boolean", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    checklist_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_checklist_steps", x => x.id);
                    table.CheckConstraint("ck_checklist_steps_context_type", "context_type >= 0 AND reference_context_type >= 0");
                    table.CheckConstraint("ck_checklist_steps_order_status", "order_status >= 0");
                    table.CheckConstraint("ck_checklist_steps_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "fk_checklist_steps_checklists_checklist_id",
                        column: x => x.checklist_id,
                        principalSchema: "project",
                        principalTable: "checklists",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_checklist_steps_checklist_id_legacy_id",
                schema: "project",
                table: "checklist_steps",
                columns: new[] { "checklist_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_checklists_tenant_id_department_id_is_project",
                schema: "project",
                table: "checklists",
                columns: new[] { "tenant_id", "department_id", "is_project" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_checklists_tenant_id_legacy_id",
                schema: "project",
                table: "checklists",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checklist_steps",
                schema: "project");

            migrationBuilder.DropTable(
                name: "checklists",
                schema: "project");
        }
    }
}
