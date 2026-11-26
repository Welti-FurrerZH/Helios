using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Customer.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Customers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customers",
                schema: "customer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(610)", maxLength: 610, nullable: false),
                    address_number = table.Column<int>(type: "integer", nullable: false),
                    invoice_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    type_number = table.Column<int>(type: "integer", nullable: false),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    second_currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bank_id = table.Column<Guid>(type: "uuid", nullable: true),
                    price_list_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    account_proposal_number = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_term_number = table.Column<int>(type: "integer", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    warehouse_invoicing_period = table.Column<int>(type: "integer", nullable: false),
                    rental_invoicing_period = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    inactive_from = table.Column<DateOnly>(type: "date", nullable: true),
                    is_blocked = table.Column<bool>(type: "boolean", nullable: false),
                    remarks = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    cost_center = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    license_type_numbers = table.Column<int[]>(type: "integer[]", nullable: false),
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
                    table.PrimaryKey("pk_customers", x => x.id);
                    table.CheckConstraint("ck_customers_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
                    table.CheckConstraint("ck_customers_number", "number >= 0");
                    table.ForeignKey(
                        name: "fk_customers_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "customer",
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customers_group_id",
                schema: "customer",
                table: "customers",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "ix_customers_tenant_id_address_id",
                schema: "customer",
                table: "customers",
                columns: new[] { "tenant_id", "address_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customers_tenant_id_legacy_id",
                schema: "customer",
                table: "customers",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_customers_tenant_id_name_number",
                schema: "customer",
                table: "customers",
                columns: new[] { "tenant_id", "name", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_customers_tenant_id_number",
                schema: "customer",
                table: "customers",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false AND number > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customers",
                schema: "customer");
        }
    }
}
