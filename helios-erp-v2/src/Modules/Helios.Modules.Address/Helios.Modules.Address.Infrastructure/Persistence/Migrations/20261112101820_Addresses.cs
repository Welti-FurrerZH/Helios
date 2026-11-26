using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Address.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Addresses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "addresses",
                schema: "address",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    salutation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    first_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    short_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address_line1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_line2 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    house_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    legacy_street_line = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    post_box = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_line5 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    zip = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    city = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    phone1 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    phone2 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    fax = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    web = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    remarks = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_business = table.Column<bool>(type: "boolean", nullable: false),
                    is_creditor = table.Column<bool>(type: "boolean", nullable: false),
                    is_agent = table.Column<bool>(type: "boolean", nullable: false),
                    is_cleaning_company = table.Column<bool>(type: "boolean", nullable: false),
                    is_shipping_company = table.Column<bool>(type: "boolean", nullable: false),
                    is_airline = table.Column<bool>(type: "boolean", nullable: false),
                    is_excluded_from_transfer = table.Column<bool>(type: "boolean", nullable: false),
                    is_address_corrected = table.Column<bool>(type: "boolean", nullable: false),
                    category_term_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    line_of_business_term_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_addresses", x => x.id);
                    table.CheckConstraint("ck_addresses_number", "number >= 0");
                    table.ForeignKey(
                        name: "fk_addresses_countries_country_id",
                        column: x => x.country_id,
                        principalSchema: "address",
                        principalTable: "countries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_addresses_salutations_salutation_id",
                        column: x => x.salutation_id,
                        principalSchema: "address",
                        principalTable: "salutations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "address_contacts",
                schema: "address",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    salutation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    fax = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    department = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    function = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    category_term_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_main_contact = table.Column<bool>(type: "boolean", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    address_entry_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_address_contacts", x => x.id);
                    table.ForeignKey(
                        name: "fk_address_contacts_addresses_address_entry_id",
                        column: x => x.address_entry_id,
                        principalSchema: "address",
                        principalTable: "addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_address_contacts_salutations_salutation_id",
                        column: x => x.salutation_id,
                        principalSchema: "address",
                        principalTable: "salutations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_address_contacts_address_entry_id_number",
                schema: "address",
                table: "address_contacts",
                columns: new[] { "address_entry_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_address_contacts_salutation_id",
                schema: "address",
                table: "address_contacts",
                column: "salutation_id");

            migrationBuilder.CreateIndex(
                name: "ix_address_contacts_tenant_id_legacy_id",
                schema: "address",
                table: "address_contacts",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_addresses_country_id",
                schema: "address",
                table: "addresses",
                column: "country_id");

            migrationBuilder.CreateIndex(
                name: "ix_addresses_salutation_id",
                schema: "address",
                table: "addresses",
                column: "salutation_id");

            migrationBuilder.CreateIndex(
                name: "ix_addresses_tenant_id_legacy_id",
                schema: "address",
                table: "addresses",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_addresses_tenant_id_name_first_name",
                schema: "address",
                table: "addresses",
                columns: new[] { "tenant_id", "name", "first_name" });

            migrationBuilder.CreateIndex(
                name: "ix_addresses_tenant_id_number",
                schema: "address",
                table: "addresses",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false AND number > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "address_contacts",
                schema: "address");

            migrationBuilder.DropTable(
                name: "addresses",
                schema: "address");
        }
    }
}
