using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DossiersAndSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dossier_number_counters",
                schema: "project",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<long>(type: "bigint", nullable: false),
                    last_serial = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dossier_number_counters", x => new { x.tenant_id, x.prefix });
                });

            migrationBuilder.CreateTable(
                name: "dossiers",
                schema: "project",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: true),
                    is_number_ambiguous = table.Column<bool>(type: "boolean", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    customer_number = table.Column<int>(type: "integer", nullable: true),
                    name1 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name2 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name3 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_on = table.Column<DateOnly>(type: "date", nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: true),
                    closing_date = table.Column<DateOnly>(type: "date", nullable: true),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consultant_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quotation_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    quotation_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    checklist_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_transferred = table.Column<bool>(type: "boolean", nullable: false),
                    is_warehouse_dossier = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_dossiers", x => x.id);
                    table.CheckConstraint("ck_dossiers_number", "number IS NULL OR number > 0");
                });

            migrationBuilder.CreateTable(
                name: "dossier_steps",
                schema: "project",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dossier_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    checklist_step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_done = table.Column<bool>(type: "boolean", nullable: false),
                    is_not_needed = table.Column<bool>(type: "boolean", nullable: false),
                    marked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    marked_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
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
                    table.PrimaryKey("pk_dossier_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_dossier_steps_checklist_steps_checklist_step_id",
                        column: x => x.checklist_step_id,
                        principalSchema: "project",
                        principalTable: "checklist_steps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dossier_steps_dossiers_dossier_id",
                        column: x => x.dossier_id,
                        principalSchema: "project",
                        principalTable: "dossiers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dossier_steps_checklist_step_id",
                schema: "project",
                table: "dossier_steps",
                column: "checklist_step_id");

            migrationBuilder.CreateIndex(
                name: "ix_dossier_steps_tenant_id_dossier_id_dossier_order_id",
                schema: "project",
                table: "dossier_steps",
                columns: new[] { "tenant_id", "dossier_id", "dossier_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_dossier_steps_tenant_id_legacy_id",
                schema: "project",
                table: "dossier_steps",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dossier_steps_dossier_point",
                schema: "project",
                table: "dossier_steps",
                columns: new[] { "dossier_id", "checklist_step_id" },
                unique: true,
                filter: "is_deleted = false AND dossier_order_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dossier_steps_order_point",
                schema: "project",
                table: "dossier_steps",
                columns: new[] { "dossier_order_id", "checklist_step_id" },
                unique: true,
                filter: "is_deleted = false AND dossier_order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_dossiers_tenant_id_customer_id",
                schema: "project",
                table: "dossiers",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_dossiers_tenant_id_department_id_is_active_closing_date",
                schema: "project",
                table: "dossiers",
                columns: new[] { "tenant_id", "department_id", "is_active", "closing_date" });

            migrationBuilder.CreateIndex(
                name: "ix_dossiers_tenant_id_legacy_id",
                schema: "project",
                table: "dossiers",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_dossiers_tenant_id_number",
                schema: "project",
                table: "dossiers",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "number IS NOT NULL AND is_deleted = false AND is_number_ambiguous = false");

            migrationBuilder.CreateIndex(
                name: "ix_dossiers_tenant_id_quotation_id",
                schema: "project",
                table: "dossiers",
                columns: new[] { "tenant_id", "quotation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_dossiers_tenant_id_responsible_user_id",
                schema: "project",
                table: "dossiers",
                columns: new[] { "tenant_id", "responsible_user_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dossier_number_counters",
                schema: "project");

            migrationBuilder.DropTable(
                name: "dossier_steps",
                schema: "project");

            migrationBuilder.DropTable(
                name: "dossiers",
                schema: "project");
        }
    }
}
