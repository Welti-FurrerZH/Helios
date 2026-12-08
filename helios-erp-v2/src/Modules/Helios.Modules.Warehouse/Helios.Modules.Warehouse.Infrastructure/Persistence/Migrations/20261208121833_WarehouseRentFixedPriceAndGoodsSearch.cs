using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseRentFixedPriceAndGoodsSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<decimal>(
                name: "fixed_price_per_period",
                schema: "warehouse",
                table: "rent_account_lines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_description_trgm",
                schema: "warehouse",
                table: "customer_goods",
                column: "description",
                filter: "is_deleted = false")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_owner_trgm",
                schema: "warehouse",
                table: "customer_goods",
                column: "owner",
                filter: "is_deleted = false")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customer_goods_description_trgm",
                schema: "warehouse",
                table: "customer_goods");

            migrationBuilder.DropIndex(
                name: "ix_customer_goods_owner_trgm",
                schema: "warehouse",
                table: "customer_goods");

            migrationBuilder.DropColumn(
                name: "fixed_price_per_period",
                schema: "warehouse",
                table: "rent_account_lines");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
