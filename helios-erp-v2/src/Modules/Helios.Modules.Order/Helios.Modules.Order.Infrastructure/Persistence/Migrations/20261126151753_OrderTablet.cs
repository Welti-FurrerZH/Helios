using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderTablet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_order_tasks_tablet_marked",
                schema: "orders",
                table: "order_tasks",
                columns: new[] { "tenant_id", "date_from" },
                filter: "transfer_status = 1 AND is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_order_tasks_tablet_marked",
                schema: "orders",
                table: "order_tasks");
        }
    }
}
