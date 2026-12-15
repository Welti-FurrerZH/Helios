using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseWms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "abbreviation",
                schema: "warehouse",
                table: "storage_locations",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "bin_height_cm",
                schema: "warehouse",
                table: "storage_locations",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "bin_length_cm",
                schema: "warehouse",
                table: "storage_locations",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "bin_width_cm",
                schema: "warehouse",
                table: "storage_locations",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_wms_warehouse",
                schema: "warehouse",
                table: "storage_locations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "pallet_capacity",
                schema: "warehouse",
                table: "storage_locations",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "serial_numbers",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_printed = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_serial_numbers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_bookings",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: true),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    booked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    line_count = table.Column<int>(type: "integer", nullable: false),
                    result = table.Column<string>(type: "jsonb", nullable: false),
                    stock_booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_bookings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_clients",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    abbreviation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consultant_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_checklist_id = table.Column<Guid>(type: "uuid", nullable: true),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    texts = table.Column<string>(type: "jsonb", nullable: false),
                    order_group = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    default_distance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: false),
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
                    table.PrimaryKey("pk_wms_clients", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_files",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_files", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_item_categories",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    translations = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("pk_wms_item_categories", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_item_groups",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    translations = table.Column<string>(type: "jsonb", nullable: true),
                    type_number = table.Column<int>(type: "integer", nullable: false),
                    is_accessories = table.Column<bool>(type: "boolean", nullable: false),
                    is_orderable = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_wms_item_groups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_item_pictures",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    picture_type = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_wms_item_pictures", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_items",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number1 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number2 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number3 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    number4 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    translations = table.Column<string>(type: "jsonb", nullable: true),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    manufacturer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit_number = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    volume = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    length = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    width = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    height = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    min_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    max_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    quantity_in_box = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    quantity_on_pallet = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    color = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    material = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_fifo = table.Column<bool>(type: "boolean", nullable: false),
                    is_lot = table.Column<bool>(type: "boolean", nullable: false),
                    has_asset_number = table.Column<bool>(type: "boolean", nullable: false),
                    has_serial_numbers = table.Column<bool>(type: "boolean", nullable: false),
                    is_warehouse_box = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_wms_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_legacy_keys",
                schema: "warehouse",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_legacy_keys", x => new { x.tenant_id, x.entity, x.legacy_id });
                });

            migrationBuilder.CreateTable(
                name: "wms_line_types",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    letter = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    translations = table.Column<string>(type: "jsonb", nullable: true),
                    causes_issue = table.Column<bool>(type: "boolean", nullable: false),
                    causes_receipt = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_wms_line_types", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_manufacturers",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    street1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street2 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    city = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    fax = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    website = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_wms_manufacturers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_orders",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<int>(type: "integer", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    portal_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_order_user_id = table.Column<int>(type: "integer", nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_wms_orders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_price_distances",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    km_from = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    km_to = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    show_in_portal = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_wms_price_distances", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_price_models",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_wms_price_models", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_relocations",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    out_booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serial_number_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    open_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    from_location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    in_booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_wms_relocations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_stock_history_runs",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_date = table.Column<DateOnly>(type: "date", nullable: false),
                    pallets = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    location_count = table.Column<int>(type: "integer", nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_wms_stock_history_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_task_documents",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    archived_document_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_wms_task_documents", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wms_tracking_entries",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serial_number_id = table.Column<Guid>(type: "uuid", nullable: true),
                    direction = table.Column<int>(type: "integer", nullable: false),
                    stage = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_cancelled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_tracking_entries", x => x.id);
                    table.CheckConstraint("ck_wms_tracking_entries_direction", "direction IN (1, 2)");
                    table.CheckConstraint("ck_wms_tracking_entries_direction_stage", "(direction = 1 AND stage BETWEEN 20 AND 29) OR (direction = 2 AND stage BETWEEN 30 AND 39)");
                    table.CheckConstraint("ck_wms_tracking_entries_quantity", "quantity > 0");
                    table.CheckConstraint("ck_wms_tracking_entries_source", "source IN (1, 2, 3)");
                    table.CheckConstraint("ck_wms_tracking_entries_stage", "stage BETWEEN 20 AND 39");
                });

            migrationBuilder.CreateTable(
                name: "wms_user_settings",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_group = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_wms_user_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "serial_number_journal",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    serial_number_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    move = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rent_account_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    asset_number = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    remarks = table.Column<string>(type: "text", nullable: false),
                    read_count = table.Column<int>(type: "integer", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    legacy_queue_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serial_number_journal", x => x.id);
                    table.ForeignKey(
                        name: "fk_serial_number_journal_serial_numbers_serial_number_id",
                        column: x => x.serial_number_id,
                        principalSchema: "warehouse",
                        principalTable: "serial_numbers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "wms_client_branches",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    abbreviation = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    notes = table.Column<string>(type: "text", nullable: false),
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
                    table.PrimaryKey("pk_wms_client_branches", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_client_branches_wms_clients_client_id",
                        column: x => x.client_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_order_lines",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    delivered_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    duration = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    line_type_number = table.Column<int>(type: "integer", nullable: false),
                    room = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    processing_state = table.Column<int>(type: "integer", nullable: false),
                    is_additional = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_wms_order_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_order_lines_wms_orders_wms_order_id",
                        column: x => x.wms_order_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_tasks",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wms_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    locked_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    locked_direction = table.Column<int>(type: "integer", nullable: true),
                    task_status_sync = table.Column<int>(type: "integer", nullable: false),
                    sync_note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("pk_wms_tasks", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_tasks_wms_orders_wms_order_id",
                        column: x => x.wms_order_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_price_step_groups",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_type_number = table.Column<int>(type: "integer", nullable: false),
                    step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_step_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_wms_price_step_groups", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_price_step_groups_wms_price_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_price_models",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_price_steps",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_type_number = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_wms_price_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_price_steps_wms_price_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_price_models",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_prices",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    distance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_wms_prices", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_prices_wms_price_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_price_models",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wms_stock_history_lines",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    location_code = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    item_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    item_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wms_stock_history_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_wms_stock_history_lines_wms_stock_history_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "warehouse",
                        principalTable: "wms_stock_history_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_storage_locations_tenant_id_parent_id_abbreviation",
                schema: "warehouse",
                table: "storage_locations",
                columns: new[] { "tenant_id", "parent_id", "abbreviation" },
                filter: "abbreviation <> '' AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_serial_number_journal_booking_id",
                schema: "warehouse",
                table: "serial_number_journal",
                column: "booking_id",
                filter: "booking_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_number_journal_rent_account_line_id",
                schema: "warehouse",
                table: "serial_number_journal",
                column: "rent_account_line_id",
                filter: "rent_account_line_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_number_journal_serial_number_id_created_at",
                schema: "warehouse",
                table: "serial_number_journal",
                columns: new[] { "serial_number_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_serial_number_journal_tenant_id_origin_legacy_id",
                schema: "warehouse",
                table: "serial_number_journal",
                columns: new[] { "tenant_id", "origin", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_location_id",
                schema: "warehouse",
                table: "serial_numbers",
                column: "location_id",
                filter: "location_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_lookup",
                schema: "warehouse",
                table: "serial_numbers",
                columns: new[] { "tenant_id", "origin", "number" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_tenant_id_client_id_state",
                schema: "warehouse",
                table: "serial_numbers",
                columns: new[] { "tenant_id", "client_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_tenant_id_item_id",
                schema: "warehouse",
                table: "serial_numbers",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_tenant_id_order_line_id",
                schema: "warehouse",
                table: "serial_numbers",
                columns: new[] { "tenant_id", "order_line_id" },
                filter: "order_line_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_tenant_id_origin_legacy_id",
                schema: "warehouse",
                table: "serial_numbers",
                columns: new[] { "tenant_id", "origin", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_serial_numbers_tenant_id_origin_number",
                schema: "warehouse",
                table: "serial_numbers",
                columns: new[] { "tenant_id", "origin", "number" },
                unique: true,
                filter: "kind = 1 AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_bookings_tenant_id_booking_id",
                schema: "warehouse",
                table: "wms_bookings",
                columns: new[] { "tenant_id", "booking_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_client_branches_client_id_number",
                schema: "warehouse",
                table: "wms_client_branches",
                columns: new[] { "client_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_client_branches_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_client_branches",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_clients_tenant_id_customer_id",
                schema: "warehouse",
                table: "wms_clients",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_clients_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_clients",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_clients_tenant_id_number",
                schema: "warehouse",
                table: "wms_clients",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_item_categories_tenant_id_client_id",
                schema: "warehouse",
                table: "wms_item_categories",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_item_categories_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_item_categories",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_item_groups_tenant_id_client_id",
                schema: "warehouse",
                table: "wms_item_groups",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_item_groups_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_item_groups",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_item_pictures_tenant_id_item_id",
                schema: "warehouse",
                table: "wms_item_pictures",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_item_pictures_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_item_pictures",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_items_tenant_id_client_id_category_id",
                schema: "warehouse",
                table: "wms_items",
                columns: new[] { "tenant_id", "client_id", "category_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_items_tenant_id_client_id_group_id",
                schema: "warehouse",
                table: "wms_items",
                columns: new[] { "tenant_id", "client_id", "group_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_items_tenant_id_client_id_manufacturer_id",
                schema: "warehouse",
                table: "wms_items",
                columns: new[] { "tenant_id", "client_id", "manufacturer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_items_tenant_id_client_id_number",
                schema: "warehouse",
                table: "wms_items",
                columns: new[] { "tenant_id", "client_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_items_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_items",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_line_types_tenant_id_number",
                schema: "warehouse",
                table: "wms_line_types",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_manufacturers_tenant_id_client_id",
                schema: "warehouse",
                table: "wms_manufacturers",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_manufacturers_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_manufacturers",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_lines_task_id_sequence",
                schema: "warehouse",
                table: "wms_order_lines",
                columns: new[] { "task_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_lines_tenant_id_item_id_processing_state",
                schema: "warehouse",
                table: "wms_order_lines",
                columns: new[] { "tenant_id", "item_id", "processing_state" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_lines_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_order_lines",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_order_lines_wms_order_id",
                schema: "warehouse",
                table: "wms_order_lines",
                column: "wms_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_wms_orders_tenant_id_client_id",
                schema: "warehouse",
                table: "wms_orders",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_orders_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_orders",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_orders_tenant_id_order_id",
                schema: "warehouse",
                table: "wms_orders",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_orders_tenant_id_request_id",
                schema: "warehouse",
                table: "wms_orders",
                columns: new[] { "tenant_id", "request_id" },
                unique: true,
                filter: "request_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_distances_tenant_id_client_id",
                schema: "warehouse",
                table: "wms_price_distances",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_distances_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_price_distances",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_models_tenant_id_client_id",
                schema: "warehouse",
                table: "wms_price_models",
                columns: new[] { "tenant_id", "client_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_models_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_price_models",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_step_groups_model_id",
                schema: "warehouse",
                table: "wms_price_step_groups",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_step_groups_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_price_step_groups",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_steps_model_id",
                schema: "warehouse",
                table: "wms_price_steps",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_wms_price_steps_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_price_steps",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_prices_model_id_category_id_distance_id_step_id",
                schema: "warehouse",
                table: "wms_prices",
                columns: new[] { "model_id", "category_id", "distance_id", "step_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_wms_prices_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_prices",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_relocations_serial_number_id",
                schema: "warehouse",
                table: "wms_relocations",
                column: "serial_number_id",
                filter: "state = 1");

            migrationBuilder.CreateIndex(
                name: "ix_wms_relocations_tenant_id_state_item_id",
                schema: "warehouse",
                table: "wms_relocations",
                columns: new[] { "tenant_id", "state", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_relocations_tenant_id_state_started_at",
                schema: "warehouse",
                table: "wms_relocations",
                columns: new[] { "tenant_id", "state", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_stock_history_lines_run_id",
                schema: "warehouse",
                table: "wms_stock_history_lines",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_wms_stock_history_runs_tenant_id_client_id_run_date",
                schema: "warehouse",
                table: "wms_stock_history_runs",
                columns: new[] { "tenant_id", "client_id", "run_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_stock_history_runs_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_stock_history_runs",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_task_documents_tenant_id_order_id",
                schema: "warehouse",
                table: "wms_task_documents",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_tasks_locked_by_user_id",
                schema: "warehouse",
                table: "wms_tasks",
                column: "locked_by_user_id",
                filter: "locked_by_user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tasks_task_status_sync",
                schema: "warehouse",
                table: "wms_tasks",
                column: "task_status_sync",
                filter: "task_status_sync = 1");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tasks_tenant_id_legacy_id",
                schema: "warehouse",
                table: "wms_tasks",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tasks_tenant_id_task_id",
                schema: "warehouse",
                table: "wms_tasks",
                columns: new[] { "tenant_id", "task_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_wms_tasks_wms_order_id",
                schema: "warehouse",
                table: "wms_tasks",
                column: "wms_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_client_recorded_at",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "client_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_operation",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "operation_id" },
                filter: "operation_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_order",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_serial_recorded_at",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "serial_number_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_task_direction_stage",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "task_id", "direction", "stage" })
                .Annotation("Npgsql:IndexInclude", new[] { "quantity", "is_cancelled" });

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_task_stage_item",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "task_id", "stage", "item_id" },
                unique: true,
                filter: "serial_number_id IS NULL AND NOT is_cancelled");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_task_stage_serial",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "task_id", "stage", "item_id", "serial_number_id" },
                unique: true,
                filter: "serial_number_id IS NOT NULL AND NOT is_cancelled");

            migrationBuilder.CreateIndex(
                name: "ix_wms_tracking_entries_tenant_legacy",
                schema: "warehouse",
                table: "wms_tracking_entries",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wms_user_settings_tenant_id_user_id",
                schema: "warehouse",
                table: "wms_user_settings",
                columns: new[] { "tenant_id", "user_id" },
                unique: true,
                filter: "is_deleted = false");

            // Von Hand (W5): Fremdschlüssel des Trackings (TRK) über die Grenze seines Aggregats und die Präfix-Suche nach
            // Seriennummern (WL); EF bildet text_pattern_ops nicht ohne Warnung ab.
            migrationBuilder.Sql(
                "ALTER TABLE warehouse.wms_tracking_entries "
                + "ADD CONSTRAINT fk_wms_tracking_entries_serial_numbers_serial_number_id FOREIGN KEY (serial_number_id) REFERENCES warehouse.serial_numbers (id) ON DELETE RESTRICT, "
                + "ADD CONSTRAINT fk_wms_tracking_entries_wms_clients_client_id FOREIGN KEY (client_id) REFERENCES warehouse.wms_clients (id) ON DELETE RESTRICT;");
            migrationBuilder.Sql(
                "CREATE INDEX ix_serial_numbers_number_prefix ON warehouse.serial_numbers (tenant_id, origin, number text_pattern_ops) WHERE is_deleted = false;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS warehouse.ix_serial_numbers_number_prefix;");
            migrationBuilder.Sql(
                "ALTER TABLE warehouse.wms_tracking_entries "
                + "DROP CONSTRAINT IF EXISTS fk_wms_tracking_entries_serial_numbers_serial_number_id, "
                + "DROP CONSTRAINT IF EXISTS fk_wms_tracking_entries_wms_clients_client_id;");

            migrationBuilder.DropTable(
                name: "serial_number_journal",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_bookings",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_client_branches",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_files",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_item_categories",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_item_groups",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_item_pictures",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_items",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_legacy_keys",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_line_types",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_manufacturers",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_order_lines",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_price_distances",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_price_step_groups",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_price_steps",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_prices",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_relocations",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_stock_history_lines",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_task_documents",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_tasks",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_tracking_entries",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_user_settings",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "serial_numbers",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_clients",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_price_models",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_stock_history_runs",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "wms_orders",
                schema: "warehouse");

            migrationBuilder.DropIndex(
                name: "ix_storage_locations_tenant_id_parent_id_abbreviation",
                schema: "warehouse",
                table: "storage_locations");

            migrationBuilder.DropColumn(
                name: "abbreviation",
                schema: "warehouse",
                table: "storage_locations");

            migrationBuilder.DropColumn(
                name: "bin_height_cm",
                schema: "warehouse",
                table: "storage_locations");

            migrationBuilder.DropColumn(
                name: "bin_length_cm",
                schema: "warehouse",
                table: "storage_locations");

            migrationBuilder.DropColumn(
                name: "bin_width_cm",
                schema: "warehouse",
                table: "storage_locations");

            migrationBuilder.DropColumn(
                name: "is_wms_warehouse",
                schema: "warehouse",
                table: "storage_locations");

            migrationBuilder.DropColumn(
                name: "pallet_capacity",
                schema: "warehouse",
                table: "storage_locations");
        }
    }
}
