using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Document.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TextDocumentsAndTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "templates",
                schema: "document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    usage = table.Column<int>(type: "integer", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contract_block_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mail_text_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mail_text_block_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_text_document_id = table.Column<int>(type: "integer", nullable: true),
                    body = table.Column<string>(type: "text", nullable: false),
                    body_fr = table.Column<string>(type: "text", nullable: false),
                    body_it = table.Column<string>(type: "text", nullable: false),
                    body_en = table.Column<string>(type: "text", nullable: false),
                    advertisement = table.Column<string>(type: "text", nullable: false),
                    advertisement_fr = table.Column<string>(type: "text", nullable: false),
                    advertisement_it = table.Column<string>(type: "text", nullable: false),
                    advertisement_en = table.Column<string>(type: "text", nullable: false),
                    footer = table.Column<string>(type: "text", nullable: false),
                    footer_fr = table.Column<string>(type: "text", nullable: false),
                    footer_it = table.Column<string>(type: "text", nullable: false),
                    footer_en = table.Column<string>(type: "text", nullable: false),
                    closing = table.Column<string>(type: "text", nullable: false),
                    closing_fr = table.Column<string>(type: "text", nullable: false),
                    closing_it = table.Column<string>(type: "text", nullable: false),
                    closing_en = table.Column<string>(type: "text", nullable: false),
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
                    table.PrimaryKey("pk_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "text_document_groups",
                schema: "document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_text_document_groups", x => x.id);
                    table.CheckConstraint("ck_text_document_groups_sort_order", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "text_documents",
                schema: "document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    path_part = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    source_directory = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    first_page_tray = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    other_pages_tray = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    text_document_group_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_text_documents", x => x.id);
                    table.CheckConstraint("ck_text_documents_language", "language IS NULL OR language IN ('de', 'fr', 'it', 'en')");
                    table.CheckConstraint("ck_text_documents_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "fk_text_documents_text_document_groups_text_document_group_id",
                        column: x => x.text_document_group_id,
                        principalSchema: "document",
                        principalTable: "text_document_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_templates_tenant_id_legacy_id",
                schema: "document",
                table: "templates",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_templates_tenant_id_usage_department_id_name_key",
                schema: "document",
                table: "templates",
                columns: new[] { "tenant_id", "usage", "department_id", "name_key" },
                unique: true,
                filter: "is_deleted = false AND department_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_templates_tenant_id_usage_name_key",
                schema: "document",
                table: "templates",
                columns: new[] { "tenant_id", "usage", "name_key" },
                unique: true,
                filter: "is_deleted = false AND department_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_text_document_groups_tenant_id_department_id",
                schema: "document",
                table: "text_document_groups",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_text_document_groups_tenant_id_legacy_id",
                schema: "document",
                table: "text_document_groups",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_text_documents_tenant_id_legacy_id",
                schema: "document",
                table: "text_documents",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_text_documents_text_document_group_id",
                schema: "document",
                table: "text_documents",
                column: "text_document_group_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "templates",
                schema: "document");

            migrationBuilder.DropTable(
                name: "text_documents",
                schema: "document");

            migrationBuilder.DropTable(
                name: "text_document_groups",
                schema: "document");
        }
    }
}
