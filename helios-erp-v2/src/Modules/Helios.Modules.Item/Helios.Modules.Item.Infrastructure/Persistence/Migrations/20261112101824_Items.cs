using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Item.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Items : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "items",
                schema: "item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number1 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number2 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number3 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number4 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit_number = table.Column<int>(type: "integer", nullable: false),
                    manufacturer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    purchase_price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    value_price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    volume = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    min_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    quantity_on_pallet = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    ledger_account_domestic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ledger_account_export_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vat_code_domestic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vat_code_export_id = table.Column<Guid>(type: "uuid", nullable: true),
                    employee_function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vehicle_function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_discount_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    is_flat_price = table.Column<bool>(type: "boolean", nullable: false),
                    is_overwritable = table.Column<bool>(type: "boolean", nullable: false),
                    has_serial_numbers = table.Column<bool>(type: "boolean", nullable: false),
                    is_warehouse_box = table.Column<bool>(type: "boolean", nullable: false),
                    print_on_empty_material_slip = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_items_categories_category_id",
                        column: x => x.category_id,
                        principalSchema: "item",
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "item",
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_items_category_id",
                schema: "item",
                table: "items",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_group_id",
                schema: "item",
                table: "items",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_tenant_id_legacy_id",
                schema: "item",
                table: "items",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_items_tenant_id_number",
                schema: "item",
                table: "items",
                columns: new[] { "tenant_id", "number" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "items",
                schema: "item");
        }
    }
}
