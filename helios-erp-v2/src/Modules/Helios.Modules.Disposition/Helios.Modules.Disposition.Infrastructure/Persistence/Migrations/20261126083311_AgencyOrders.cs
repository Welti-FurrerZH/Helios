using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Disposition.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgencyOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "disposition");

            migrationBuilder.CreateTable(
                name: "agency_orders",
                schema: "disposition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agency_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    send_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    remarks = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_agency_orders", x => x.id);
                    table.CheckConstraint("ck_agency_orders_status", "status IN (1, 9, 54)");
                });

            migrationBuilder.CreateTable(
                name: "agency_order_papers",
                schema: "disposition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_included = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    agency_order_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agency_order_papers", x => x.id);
                    table.ForeignKey(
                        name: "fk_agency_order_papers_agency_orders_agency_order_id",
                        column: x => x.agency_order_id,
                        principalSchema: "disposition",
                        principalTable: "agency_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agency_order_papers_agency_order_id_task_id",
                schema: "disposition",
                table: "agency_order_papers",
                columns: new[] { "agency_order_id", "task_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agency_order_papers_legacy_id",
                schema: "disposition",
                table: "agency_order_papers",
                column: "legacy_id",
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agency_orders_tenant_id_agency_id_order_date_department_id",
                schema: "disposition",
                table: "agency_orders",
                columns: new[] { "tenant_id", "agency_id", "order_date", "department_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_agency_orders_tenant_id_legacy_id",
                schema: "disposition",
                table: "agency_orders",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agency_orders_tenant_id_order_date_department_id",
                schema: "disposition",
                table: "agency_orders",
                columns: new[] { "tenant_id", "order_date", "department_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agency_order_papers",
                schema: "disposition");

            migrationBuilder.DropTable(
                name: "agency_orders",
                schema: "disposition");
        }
    }
}
