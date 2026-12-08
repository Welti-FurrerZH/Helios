using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseStockSyncAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_sync_attempt_at",
                schema: "warehouse",
                table: "stock_movements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "sync_attempts",
                schema: "warehouse",
                table: "stock_movements",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_order_sync_sync_attempts_booked_at",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "order_sync", "sync_attempts", "booked_at" },
                filter: "order_sync = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_stock_movements_order_sync_sync_attempts_booked_at",
                schema: "warehouse",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "last_sync_attempt_at",
                schema: "warehouse",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "sync_attempts",
                schema: "warehouse",
                table: "stock_movements");
        }
    }
}
