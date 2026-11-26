using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyProfileAndDepartments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "advertisement_text",
                schema: "system_admin",
                table: "companies",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "blue_paper_printer",
                schema: "system_admin",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "business",
                schema: "system_admin",
                table: "companies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "city",
                schema: "system_admin",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "contact_legacy_id",
                schema: "system_admin",
                table: "companies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contact_person",
                schema: "system_admin",
                table: "companies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "country_legacy_id",
                schema: "system_admin",
                table: "companies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "currency_id",
                schema: "system_admin",
                table: "companies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "document_path",
                schema: "system_admin",
                table: "companies",
                type: "character varying(260)",
                maxLength: 260,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "system_admin",
                table: "companies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "esr_record_type",
                schema: "system_admin",
                table: "companies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fax",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "house_number",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "invoice_printer",
                schema: "system_admin",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "is_invoice_value_date_editable",
                schema: "system_admin",
                table: "companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "language_legacy_id",
                schema: "system_admin",
                table: "companies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mobile",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "omit_customer_in_payment_reference",
                schema: "system_admin",
                table: "companies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "payment_reference_prefix",
                schema: "system_admin",
                table: "companies",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "period_closing_date",
                schema: "system_admin",
                table: "companies",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "phone2",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "post_account_display",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "post_account_number",
                schema: "system_admin",
                table: "companies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "postal_code",
                schema: "system_admin",
                table: "companies",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "price_list_legacy_id",
                schema: "system_admin",
                table: "companies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "qr_iban",
                schema: "system_admin",
                table: "companies",
                type: "character varying(34)",
                maxLength: 34,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "red_paper_printer",
                schema: "system_admin",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "save_path",
                schema: "system_admin",
                table: "companies",
                type: "character varying(260)",
                maxLength: 260,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "state",
                schema: "system_admin",
                table: "companies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "street",
                schema: "system_admin",
                table: "companies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "template_path",
                schema: "system_admin",
                table: "companies",
                type: "character varying(260)",
                maxLength: 260,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "vat_number",
                schema: "system_admin",
                table: "companies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "website",
                schema: "system_admin",
                table: "companies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "departments",
                schema: "system_admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    abbreviation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    is_scheduling_department = table.Column<bool>(type: "boolean", nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    price_list_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    document_path = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    template_path = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    save_path = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    first_page_tray = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    other_pages_tray = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    high_value_quotation_text = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    document_header = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    terms = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: false),
                    document_footer = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    print_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    city = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    remarks = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    text_translations = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_departments", x => x.id);
                    table.CheckConstraint("ck_departments_number", "number >= 0");
                });

            migrationBuilder.CreateTable(
                name: "department_branches",
                schema: "system_admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_department_branches", x => x.id);
                    table.CheckConstraint("ck_department_branches_number", "number >= 0");
                    table.ForeignKey(
                        name: "fk_department_branches_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "system_admin",
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "department_locations",
                schema: "system_admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    abbreviation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_department_locations", x => x.id);
                    table.CheckConstraint("ck_department_locations_number", "number >= 0");
                    table.ForeignKey(
                        name: "fk_department_locations_departments_department_id",
                        column: x => x.department_id,
                        principalSchema: "system_admin",
                        principalTable: "departments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_department_branches_department_id_legacy_id",
                schema: "system_admin",
                table: "department_branches",
                columns: new[] { "department_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_department_locations_department_id_legacy_id",
                schema: "system_admin",
                table: "department_locations",
                columns: new[] { "department_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_departments_tenant_id_legacy_id",
                schema: "system_admin",
                table: "departments",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_departments_tenant_id_number",
                schema: "system_admin",
                table: "departments",
                columns: new[] { "tenant_id", "number" },
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "department_branches",
                schema: "system_admin");

            migrationBuilder.DropTable(
                name: "department_locations",
                schema: "system_admin");

            migrationBuilder.DropTable(
                name: "departments",
                schema: "system_admin");

            migrationBuilder.DropColumn(
                name: "advertisement_text",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "blue_paper_printer",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "business",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "city",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "contact_legacy_id",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "contact_person",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "country_legacy_id",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "currency_id",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "document_path",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "esr_record_type",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "fax",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "house_number",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "invoice_printer",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "is_invoice_value_date_editable",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "language_legacy_id",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "mobile",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "omit_customer_in_payment_reference",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "payment_reference_prefix",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "period_closing_date",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "phone2",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "post_account_display",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "post_account_number",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "postal_code",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "price_list_legacy_id",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "qr_iban",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "red_paper_printer",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "save_path",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "state",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "street",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "template_path",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "vat_number",
                schema: "system_admin",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "website",
                schema: "system_admin",
                table: "companies");
        }
    }
}
