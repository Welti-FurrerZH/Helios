using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseWmsDevicesPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wms_barcode_rules",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    match_kind = table.Column<short>(type: "smallint", nullable: false),
                    pattern = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    transform = table.Column<short>(type: "smallint", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_wms_barcode_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_order_portal_data",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number = table.Column<int>(type: "integer", nullable: false),
                    task_number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: true),
                    customer_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cost_center = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contact_person = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contact_phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contact_mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contact_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    execution_date = table.Column<DateOnly>(type: "date", nullable: true),
                    execution_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    description = table.Column<string>(type: "text", nullable: false),
                    remarks = table.Column<string>(type: "text", nullable: false),
                    requested_status = table.Column<int>(type: "integer", nullable: false),
                    names1 = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    names2 = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    addresses = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("pk_wms_order_portal_data", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_access",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_wms_portal_access", x => x.id);
                    table.CheckConstraint("ck_wms_portal_access_revision", "revision >= 0");
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_accounts",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    normalized_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    zip = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    state = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    password_hash = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    password_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failed_sign_ins = table.Column<int>(type: "integer", nullable: false),
                    locked_out_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_sign_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    invited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    invited_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    is_main_account = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_identity_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    legacy_user_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_wms_portal_accounts", x => x.id);
                    table.CheckConstraint("ck_wms_portal_accounts_failed_sign_ins", "failed_sign_ins >= 0");
                    table.CheckConstraint("ck_wms_portal_accounts_status", "status BETWEEN 1 AND 4");
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_addresses",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    building_number = table.Column<int>(type: "integer", nullable: true),
                    short_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    address_line1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_line2 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_line3 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    building_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    zip = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    web = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_wms_portal_addresses", x => x.id);
                    table.CheckConstraint("ck_wms_portal_addresses_building_number", "building_number IS NULL OR building_number >= 0");
                    table.CheckConstraint("ck_wms_portal_addresses_number", "number >= 1");
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_client_settings",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    confirmation_recipients = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    confirmation_text = table.Column<string>(type: "text", nullable: true),
                    show_item_prices = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_wms_portal_client_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_events",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: true),
                    detail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_portal_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_notifications",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    variant = table.Column<short>(type: "smallint", nullable: true),
                    is_urgent = table.Column<bool>(type: "boolean", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_portal_notifications", x => x.id);
                    table.CheckConstraint("ck_wms_portal_notifications_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_wms_portal_notifications_kind", "kind BETWEEN 1 AND 6");
                    table.CheckConstraint("ck_wms_portal_notifications_snapshot", "kind > 3 OR snapshot IS NOT NULL");
                    table.CheckConstraint("ck_wms_portal_notifications_status", "status BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_wms_portal_notifications_variant", "(kind <= 3) = (variant IS NOT NULL) AND (variant IS NULL OR variant BETWEEN 1 AND 4)");
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_roles",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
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
                    table.PrimaryKey("pk_wms_portal_roles", x => x.id);
                    table.CheckConstraint("ck_wms_portal_roles_number", "number >= 1");
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_sessions",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    end_reason = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    client_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_portal_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_tokens",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purpose = table.Column<short>(type: "smallint", nullable: false),
                    token_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_portal_tokens", x => x.id);
                    table.CheckConstraint("ck_wms_portal_tokens_purpose", "purpose IN (1, 2)");
                });

            migrationBuilder.CreateTable(
                name: "wms_scan_drafts",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    function = table.Column<short>(type: "smallint", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    line_count = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_scan_drafts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_portal_permissions",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    function = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_portal_permissions", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_portal_permissions_wms_portal_access_access_id",
                        column: x => x.access_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_portal_access",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_scan_draft_lines",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    scan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    serial_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_serial = table.Column<bool>(type: "boolean", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    is_foreign = table.Column<bool>(type: "boolean", nullable: false),
                    overbooking_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    target_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    source_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    batch_number = table.Column<int>(type: "integer", nullable: true),
                    scanned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_scan_draft_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_scan_draft_lines_wms_scan_drafts_draft_id",
                        column: x => x.draft_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_scan_drafts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_serial_number_journal_tenant_id_order_line_id",
                schema: "warehouse",
                table: "serial_number_journal",
                columns: new[] { "tenant_id", "order_line_id" },
                filter: "order_line_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_barcode_rules_tenant_id_client_id_sort_order",
                schema: "warehouse",
                table: "wms_barcode_rules",
                columns: new[] { "tenant_id", "client_id", "sort_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_portal_data_tenant_id_client_id_cost_center",
                schema: "warehouse",
                table: "wms_order_portal_data",
                columns: new[] { "tenant_id", "client_id", "cost_center" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_portal_data_tenant_id_client_id_execution_date",
                schema: "warehouse",
                table: "wms_order_portal_data",
                columns: new[] { "tenant_id", "client_id", "execution_date" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_portal_data_tenant_id_client_id_order_number",
                schema: "warehouse",
                table: "wms_order_portal_data",
                columns: new[] { "tenant_id", "client_id", "order_number" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_portal_data_tenant_id_client_id_title",
                schema: "warehouse",
                table: "wms_order_portal_data",
                columns: new[] { "tenant_id", "client_id", "title" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_portal_data_tenant_id_order_id",
                schema: "warehouse",
                table: "wms_order_portal_data",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_access_client",
                schema: "warehouse",
                table: "wms_portal_access",
                column: "wms_client_id",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_accounts_client_status",
                schema: "warehouse",
                table: "wms_portal_accounts",
                columns: new[] { "wms_client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_accounts_legacy_identity",
                schema: "warehouse",
                table: "wms_portal_accounts",
                column: "legacy_identity_id",
                unique: true,
                filter: "legacy_identity_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_accounts_normalized_email",
                schema: "warehouse",
                table: "wms_portal_accounts",
                column: "normalized_email",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_accounts_role",
                schema: "warehouse",
                table: "wms_portal_accounts",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_accounts_tenant_legacy_user",
                schema: "warehouse",
                table: "wms_portal_accounts",
                columns: new[] { "tenant_id", "legacy_user_id" },
                filter: "legacy_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_accounts_tenant_status",
                schema: "warehouse",
                table: "wms_portal_accounts",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_addresses_client_name",
                schema: "warehouse",
                table: "wms_portal_addresses",
                columns: new[] { "wms_client_id", "name" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_addresses_client_number",
                schema: "warehouse",
                table: "wms_portal_addresses",
                columns: new[] { "wms_client_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_addresses_client_zip",
                schema: "warehouse",
                table: "wms_portal_addresses",
                columns: new[] { "wms_client_id", "zip" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_addresses_tenant_legacy",
                schema: "warehouse",
                table: "wms_portal_addresses",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_client_settings_client",
                schema: "warehouse",
                table: "wms_portal_client_settings",
                column: "wms_client_id",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_client_settings_tenant_legacy",
                schema: "warehouse",
                table: "wms_portal_client_settings",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_events_account_at",
                schema: "warehouse",
                table: "wms_portal_events",
                columns: new[] { "account_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_events_at",
                schema: "warehouse",
                table: "wms_portal_events",
                column: "at");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_events_order_operation",
                schema: "warehouse",
                table: "wms_portal_events",
                columns: new[] { "account_id", "kind", "detail" },
                unique: true,
                filter: "kind IN ('order_created', 'order_changed', 'order_deleted')");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_notifications_client_created",
                schema: "warehouse",
                table: "wms_portal_notifications",
                columns: new[] { "wms_client_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_notifications_client_status",
                schema: "warehouse",
                table: "wms_portal_notifications",
                columns: new[] { "wms_client_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_notifications_due",
                schema: "warehouse",
                table: "wms_portal_notifications",
                columns: new[] { "status", "next_attempt_at" },
                filter: "status = 1");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_notifications_order",
                schema: "warehouse",
                table: "wms_portal_notifications",
                column: "order_id",
                filter: "order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_permissions_access_role_function",
                schema: "warehouse",
                table: "wms_portal_permissions",
                columns: new[] { "access_id", "role_id", "function" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_permissions_tenant_legacy",
                schema: "warehouse",
                table: "wms_portal_permissions",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_roles_tenant_legacy",
                schema: "warehouse",
                table: "wms_portal_roles",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_roles_tenant_number",
                schema: "warehouse",
                table: "wms_portal_roles",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_sessions_account_ended",
                schema: "warehouse",
                table: "wms_portal_sessions",
                columns: new[] { "account_id", "ended_at" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_sessions_expires_at",
                schema: "warehouse",
                table: "wms_portal_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_sessions_token_hash",
                schema: "warehouse",
                table: "wms_portal_sessions",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_tokens_account_purpose_open",
                schema: "warehouse",
                table: "wms_portal_tokens",
                columns: new[] { "account_id", "purpose" },
                filter: "used_at IS NULL AND revoked_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_tokens_expires_at",
                schema: "warehouse",
                table: "wms_portal_tokens",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_wms_portal_tokens_token_hash",
                schema: "warehouse",
                table: "wms_portal_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_scan_draft_lines_draft_id_code",
                schema: "warehouse",
                table: "wms_scan_draft_lines",
                columns: new[] { "draft_id", "code" },
                unique: true,
                filter: "is_serial");

            migrationBuilder.CreateIndex(
                name: "ix_wms_scan_draft_lines_draft_id_scan_id",
                schema: "warehouse",
                table: "wms_scan_draft_lines",
                columns: new[] { "draft_id", "scan_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_scan_drafts_tenant_id_task_id_function",
                schema: "warehouse",
                table: "wms_scan_drafts",
                columns: new[] { "tenant_id", "task_id", "function" },
                unique: true,
                filter: "task_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_scan_drafts_tenant_id_user_id_function",
                schema: "warehouse",
                table: "wms_scan_drafts",
                columns: new[] { "tenant_id", "user_id", "function" },
                unique: true,
                filter: "task_id IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wms_barcode_rules",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_order_portal_data",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_accounts",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_addresses",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_client_settings",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_events",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_notifications",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_permissions",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_roles",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_sessions",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_tokens",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_scan_draft_lines",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_portal_access",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_scan_drafts",
                schema: "warehouse");

            migrationBuilder.DropIndex(
                name: "ix_serial_number_journal_tenant_id_order_line_id",
                schema: "warehouse",
                table: "serial_number_journal");
        }
    }
}
