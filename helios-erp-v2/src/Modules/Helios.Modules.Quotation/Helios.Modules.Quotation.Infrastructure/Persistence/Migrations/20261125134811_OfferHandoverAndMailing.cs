using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfferHandoverAndMailing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "offer_follow_ups",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_number = table.Column<string>(type: "character varying(62)", maxLength: 62, nullable: false),
                    copy_offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    copy_number = table.Column<string>(type: "character varying(62)", maxLength: 62, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mail_text_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mail_text_block_id = table.Column<Guid>(type: "uuid", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    run_date = table.Column<DateOnly>(type: "date", nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    sender = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    reply_to = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    recipient = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    body = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    attachment_template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    warnings = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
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
                    table.PrimaryKey("pk_offer_follow_ups", x => x.id);
                    table.CheckConstraint("ck_offer_follow_ups_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_offer_follow_ups_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
                });

            migrationBuilder.CreateTable(
                name: "offer_order_links",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("pk_offer_order_links", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_offer_follow_ups_tenant_id_copy_offer_id",
                schema: "quotation",
                table: "offer_follow_ups",
                columns: new[] { "tenant_id", "copy_offer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_follow_ups_tenant_id_source_offer_id",
                schema: "quotation",
                table: "offer_follow_ups",
                columns: new[] { "tenant_id", "source_offer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_follow_ups_tenant_id_status",
                schema: "quotation",
                table: "offer_follow_ups",
                columns: new[] { "tenant_id", "status" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offer_order_links_tenant_id_offer_id_order_id",
                schema: "quotation",
                table: "offer_order_links",
                columns: new[] { "tenant_id", "offer_id", "order_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offer_order_links_tenant_id_order_id",
                schema: "quotation",
                table: "offer_order_links",
                columns: new[] { "tenant_id", "order_id" },
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "offer_follow_ups",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_order_links",
                schema: "quotation");
        }
    }
}
