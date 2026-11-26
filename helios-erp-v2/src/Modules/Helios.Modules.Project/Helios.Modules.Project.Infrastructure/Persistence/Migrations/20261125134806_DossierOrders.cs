using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Project.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DossierOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dossier_orders",
                schema: "project",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    checklist_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_dossier_orders", x => x.id);
                    table.CheckConstraint("ck_dossier_orders_order", "order_id IS NOT NULL OR order_legacy_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_dossier_orders_dossiers_dossier_id",
                        column: x => x.dossier_id,
                        principalSchema: "project",
                        principalTable: "dossiers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dossier_orders_dossier_id",
                schema: "project",
                table: "dossier_orders",
                column: "dossier_id");

            migrationBuilder.CreateIndex(
                name: "ix_dossier_orders_tenant_id_dossier_id",
                schema: "project",
                table: "dossier_orders",
                columns: new[] { "tenant_id", "dossier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_dossier_orders_tenant_id_legacy_id",
                schema: "project",
                table: "dossier_orders",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_dossier_orders_tenant_id_order_legacy_id",
                schema: "project",
                table: "dossier_orders",
                columns: new[] { "tenant_id", "order_legacy_id" },
                filter: "order_legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dossier_orders_order",
                schema: "project",
                table: "dossier_orders",
                columns: new[] { "tenant_id", "order_id" },
                unique: true,
                filter: "is_deleted = false AND order_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_dossier_steps_dossier_orders_dossier_order_id",
                schema: "project",
                table: "dossier_steps",
                column: "dossier_order_id",
                principalSchema: "project",
                principalTable: "dossier_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_dossier_steps_dossier_orders_dossier_order_id",
                schema: "project",
                table: "dossier_steps");

            migrationBuilder.DropTable(
                name: "dossier_orders",
                schema: "project");
        }
    }
}
