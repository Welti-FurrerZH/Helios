using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialContractsMailTextsAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "quotation");

            migrationBuilder.CreateTable(
                name: "attachments",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    file_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    has_content = table.Column<bool>(type: "boolean", nullable: false),
                    content_size = table.Column<long>(type: "bigint", nullable: true),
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
                    table.PrimaryKey("pk_attachments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "contracts",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_contracts", x => x.id);
                    table.CheckConstraint("ck_contracts_sort_order", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "mail_texts",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    usage = table.Column<int>(type: "integer", nullable: false),
                    days_back = table.Column<int>(type: "integer", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_mail_texts", x => x.id);
                    table.CheckConstraint("ck_mail_texts_days_back", "days_back >= 0");
                    table.CheckConstraint("ck_mail_texts_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
                    table.CheckConstraint("ck_mail_texts_sort_order", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "contract_blocks",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    text = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                    title_fr = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    text_fr = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                    title_it = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    text_it = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                    title_en = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    text_en = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contract_blocks", x => x.id);
                    table.CheckConstraint("ck_contract_blocks_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "fk_contract_blocks_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "quotation",
                        principalTable: "contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mail_text_blocks",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    title_fr = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body_fr = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    title_it = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body_it = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    title_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body_en = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    mail_text_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mail_text_blocks", x => x.id);
                    table.CheckConstraint("ck_mail_text_blocks_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "fk_mail_text_blocks_mail_texts_mail_text_id",
                        column: x => x.mail_text_id,
                        principalSchema: "quotation",
                        principalTable: "mail_texts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_tenant_id_department_id",
                schema: "quotation",
                table: "attachments",
                columns: new[] { "tenant_id", "department_id" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_attachments_tenant_id_legacy_id",
                schema: "quotation",
                table: "attachments",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_contract_blocks_contract_id_legacy_id",
                schema: "quotation",
                table: "contract_blocks",
                columns: new[] { "contract_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_contract_blocks_contract_id_sort_order",
                schema: "quotation",
                table: "contract_blocks",
                columns: new[] { "contract_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_contracts_tenant_id_legacy_id",
                schema: "quotation",
                table: "contracts",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_contracts_tenant_id_sort_order",
                schema: "quotation",
                table: "contracts",
                columns: new[] { "tenant_id", "sort_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_mail_text_blocks_mail_text_id_legacy_id",
                schema: "quotation",
                table: "mail_text_blocks",
                columns: new[] { "mail_text_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_mail_texts_tenant_id_department_id_sort_order",
                schema: "quotation",
                table: "mail_texts",
                columns: new[] { "tenant_id", "department_id", "sort_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_mail_texts_tenant_id_legacy_id",
                schema: "quotation",
                table: "mail_texts",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attachments",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "contract_blocks",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "mail_text_blocks",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "contracts",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "mail_texts",
                schema: "quotation");
        }
    }
}
