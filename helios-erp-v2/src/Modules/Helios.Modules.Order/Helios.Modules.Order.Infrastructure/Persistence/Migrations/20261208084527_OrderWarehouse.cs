using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderWarehouse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_warehouse_deliveries",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("pk_order_warehouse_deliveries", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_warehouse_deliveries_order_positions_position_id",
                        column: x => x.position_id,
                        principalSchema: "orders",
                        principalTable: "order_positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_number_deleted",
                schema: "orders",
                table: "orders",
                columns: new[] { "tenant_id", "number" },
                filter: "is_deleted = true");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_ready_for_warehouse",
                schema: "orders",
                table: "order_positions",
                columns: new[] { "tenant_id", "task_id" },
                filter: "status = 20 AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_warehouse_rent",
                schema: "orders",
                table: "order_positions",
                column: "order_id",
                filter: "is_warehouse_rent AND NOT is_deleted");

            migrationBuilder.CreateIndex(
                name: "ix_order_warehouse_deliveries_position_id",
                schema: "orders",
                table: "order_warehouse_deliveries",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_warehouse_deliveries_tenant_id_movement_id",
                schema: "orders",
                table: "order_warehouse_deliveries",
                columns: new[] { "tenant_id", "movement_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_warehouse_deliveries",
                schema: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_tenant_id_number_deleted",
                schema: "orders",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_order_positions_ready_for_warehouse",
                schema: "orders",
                table: "order_positions");

            migrationBuilder.DropIndex(
                name: "ix_order_positions_warehouse_rent",
                schema: "orders",
                table: "order_positions");
        }
    }
}
