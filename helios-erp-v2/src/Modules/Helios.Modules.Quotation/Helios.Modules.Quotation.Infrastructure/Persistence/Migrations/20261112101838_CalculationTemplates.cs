using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalculationTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "calculation_templates",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    carrier_type_number = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_calculation_templates", x => x.id);
                    table.CheckConstraint("ck_calculation_templates_carrier_type_number", "carrier_type_number >= 0");
                });

            migrationBuilder.CreateTable(
                name: "calculation_template_lines",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    is_service_item = table.Column<bool>(type: "boolean", nullable: false),
                    is_sales_item = table.Column<bool>(type: "boolean", nullable: false),
                    is_included = table.Column<bool>(type: "boolean", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    sales_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    calc_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    calculation_template_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calculation_template_lines", x => x.id);
                    table.CheckConstraint("ck_calculation_template_lines_sort_order", "sort_order >= 0 AND sort_order <= 997");
                    table.ForeignKey(
                        name: "fk_calculation_template_lines_calculation_templates_calculatio~",
                        column: x => x.calculation_template_id,
                        principalSchema: "quotation",
                        principalTable: "calculation_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_calculation_template_lines_calculation_template_id_legacy_id",
                schema: "quotation",
                table: "calculation_template_lines",
                columns: new[] { "calculation_template_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_calculation_template_lines_calculation_template_id_sort_ord~",
                schema: "quotation",
                table: "calculation_template_lines",
                columns: new[] { "calculation_template_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_calculation_templates_tenant_id_carrier_type_number",
                schema: "quotation",
                table: "calculation_templates",
                columns: new[] { "tenant_id", "carrier_type_number" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_calculation_templates_tenant_id_legacy_id",
                schema: "quotation",
                table: "calculation_templates",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "calculation_template_lines",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "calculation_templates",
                schema: "quotation");
        }
    }
}
