using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Document.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PrintLayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "print_layout_id",
                schema: "document",
                table: "templates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "print_layouts",
                schema: "document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    logo = table.Column<byte[]>(type: "bytea", nullable: true),
                    logo_content_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    logo_pixel_width = table.Column<int>(type: "integer", nullable: false),
                    logo_pixel_height = table.Column<int>(type: "integer", nullable: false),
                    logo_position = table.Column<int>(type: "integer", nullable: false),
                    logo_width_mm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    sender_line = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    header_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    footer_text = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: false),
                    margin_top_mm = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    margin_right_mm = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    margin_bottom_mm = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    margin_left_mm = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    address_window = table.Column<int>(type: "integer", nullable: false),
                    font_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    font_size_pt = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    show_page_numbers = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_print_layouts", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_print_layouts_tenant_id",
                schema: "document",
                table: "print_layouts",
                column: "tenant_id",
                unique: true,
                filter: "is_deleted = false AND is_default = true AND department_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_print_layouts_tenant_id_department_id",
                schema: "document",
                table: "print_layouts",
                columns: new[] { "tenant_id", "department_id" },
                unique: true,
                filter: "is_deleted = false AND is_default = true AND department_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_print_layouts_tenant_id_department_id_name_key",
                schema: "document",
                table: "print_layouts",
                columns: new[] { "tenant_id", "department_id", "name_key" },
                unique: true,
                filter: "is_deleted = false AND department_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_print_layouts_tenant_id_name_key",
                schema: "document",
                table: "print_layouts",
                columns: new[] { "tenant_id", "name_key" },
                unique: true,
                filter: "is_deleted = false AND department_id IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "print_layouts",
                schema: "document");

            migrationBuilder.DropColumn(
                name: "print_layout_id",
                schema: "document",
                table: "templates");
        }
    }
}
