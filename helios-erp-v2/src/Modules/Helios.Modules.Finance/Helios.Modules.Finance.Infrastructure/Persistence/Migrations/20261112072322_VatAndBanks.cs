using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VatAndBanks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "banks",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    account_holder = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    street = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address_line2 = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    canton = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    iban = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    bic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    clearing_number = table.Column<int>(type: "integer", nullable: true),
                    qr_iban = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    reference_customer_id = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    use_qr_reference = table.Column<bool>(type: "boolean", nullable: false),
                    postal_account_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    esr_customer_id = table.Column<int>(type: "integer", nullable: true),
                    esr_record_type = table.Column<int>(type: "integer", nullable: true),
                    reference_group_size = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_banks", x => x.id);
                    table.ForeignKey(
                        name: "fk_banks_currencies_currency_id",
                        column: x => x.currency_id,
                        principalSchema: "finance",
                        principalTable: "currencies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vat_codes",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    vat_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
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
                    table.PrimaryKey("pk_vat_codes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vat_rates",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    vat_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    percentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_rates", x => x.id);
                    table.CheckConstraint("ck_vat_rates_percentage", "percentage >= 0 AND percentage <= 100");
                    table.CheckConstraint("ck_vat_rates_validity", "valid_from <= valid_to");
                    table.ForeignKey(
                        name: "fk_vat_rates_vat_codes_vat_code_id",
                        column: x => x.vat_code_id,
                        principalSchema: "finance",
                        principalTable: "vat_codes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_banks_currency_id",
                schema: "finance",
                table: "banks",
                column: "currency_id");

            migrationBuilder.CreateIndex(
                name: "ix_banks_tenant_id_currency_id",
                schema: "finance",
                table: "banks",
                columns: new[] { "tenant_id", "currency_id" });

            migrationBuilder.CreateIndex(
                name: "ix_banks_tenant_id_legacy_id",
                schema: "finance",
                table: "banks",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vat_codes_tenant_id_legacy_id",
                schema: "finance",
                table: "vat_codes",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vat_rates_legacy_id",
                schema: "finance",
                table: "vat_rates",
                column: "legacy_id",
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vat_rates_vat_code_id_valid_from",
                schema: "finance",
                table: "vat_rates",
                columns: new[] { "vat_code_id", "valid_from" });

            // Von Hand ergänzt: aktive Sätze eines MwSt.-Codes dürfen sich nicht überschneiden.
            // (btree_gist legt bereits die Migration InitialCurrencies an.)
            migrationBuilder.Sql(
                """
                ALTER TABLE finance.vat_rates
                    ADD CONSTRAINT ex_vat_rates_no_overlap
                    EXCLUDE USING gist (vat_code_id WITH =, daterange(valid_from, valid_to, '[]') WITH &&)
                    WHERE (NOT is_deleted);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "banks",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "vat_rates",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "vat_codes",
                schema: "finance");
        }
    }
}
