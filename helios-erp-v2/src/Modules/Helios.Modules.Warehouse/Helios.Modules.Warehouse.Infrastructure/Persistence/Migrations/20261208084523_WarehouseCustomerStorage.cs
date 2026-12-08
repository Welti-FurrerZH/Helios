using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseCustomerStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_goods",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unique_number = table.Column<int>(type: "integer", nullable: false),
                    label_number = table.Column<int>(type: "integer", nullable: true),
                    is_crate = table.Column<bool>(type: "boolean", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    remarks = table.Column<string>(type: "text", nullable: false),
                    owner = table.Column<string>(type: "text", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    returned_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    net_weight = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    stored_since = table.Column<DateOnly>(type: "date", nullable: true),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rent_account_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fine_art_details = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("pk_customer_goods", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_storage_positions",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("pk_customer_storage_positions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_goods_journal",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    good_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    movement = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    value_date = table.Column<DateOnly>(type: "date", nullable: false),
                    moved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    from_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fine_art_details = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("pk_customer_goods_journal", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_goods_journal_customer_goods_good_id",
                        column: x => x.good_id,
                        principalSchema: "warehouse",
                        principalTable: "customer_goods",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_own",
                schema: "warehouse",
                table: "stock_movements",
                column: "tenant_id",
                filter: "origin <> 9");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_department",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_scheduling_department",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "scheduling_department_id" },
                filter: "scheduling_department_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_location",
                schema: "warehouse",
                table: "customer_goods",
                column: "location_id",
                filter: "location_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_rent_account_line",
                schema: "warehouse",
                table: "customer_goods",
                column: "rent_account_line_id",
                filter: "rent_account_line_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_tenant_id_customer_id_label_number",
                schema: "warehouse",
                table: "customer_goods",
                columns: new[] { "tenant_id", "customer_id", "label_number" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_tenant_id_legacy_id",
                schema: "warehouse",
                table: "customer_goods",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_tenant_id_unique_number",
                schema: "warehouse",
                table: "customer_goods",
                columns: new[] { "tenant_id", "unique_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_journal_good_moved_at",
                schema: "warehouse",
                table: "customer_goods_journal",
                columns: new[] { "good_id", "moved_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_journal_order",
                schema: "warehouse",
                table: "customer_goods_journal",
                column: "order_id",
                filter: "order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_goods_journal_tenant_id_legacy_id",
                schema: "warehouse",
                table: "customer_goods_journal",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customer_storage_positions_line_id",
                schema: "warehouse",
                table: "customer_storage_positions",
                column: "line_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_storage_positions_tenant_id_order_id",
                schema: "warehouse",
                table: "customer_storage_positions",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customer_storage_positions_position",
                schema: "warehouse",
                table: "customer_storage_positions",
                columns: new[] { "tenant_id", "position_id" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_goods_journal",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "customer_storage_positions",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "customer_goods",
                schema: "warehouse");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_tenant_id_own",
                schema: "warehouse",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "ix_rent_account_lines_department",
                schema: "warehouse",
                table: "rent_account_lines");

            migrationBuilder.DropIndex(
                name: "ix_rent_account_lines_scheduling_department",
                schema: "warehouse",
                table: "rent_account_lines");
        }
    }
}
