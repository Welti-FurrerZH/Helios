using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "warehouse");

            migrationBuilder.CreateTable(
                name: "inventory_runs",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    inventory_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_inventory_runs", x => x.id);
                    table.CheckConstraint("ck_inventory_runs_status", "status IN (1, 2, 3, 4)");
                });

            migrationBuilder.CreateTable(
                name: "location_occupancies",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_number = table.Column<int>(type: "integer", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    legacy_goods_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_location_occupancies", x => x.id);
                    table.CheckConstraint("ck_location_occupancies_source", "source IN (1, 2)");
                });

            migrationBuilder.CreateTable(
                name: "rent_accounts",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_rent_accounts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rent_history_runs",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_date = table.Column<DateOnly>(type: "date", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    entry_count = table.Column<int>(type: "integer", nullable: false),
                    failed = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_rent_history_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rent_transfers",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_dossier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_dossier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    moved_count = table.Column<int>(type: "integer", nullable: false),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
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
                    table.PrimaryKey("pk_rent_transfers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stock_balances",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    stored_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_detail_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_balances", x => x.id);
                    table.CheckConstraint("ck_stock_balances_quantity", "quantity >= 0");
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    from_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    to_path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    value_date = table.Column<DateOnly>(type: "date", nullable: false),
                    booked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    booked_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booked_by_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_return = table.Column<bool>(type: "boolean", nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    inventory_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    order_sync = table.Column<int>(type: "integer", nullable: false),
                    sync_note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_kind", "kind IN (1, 2, 3)");
                    table.CheckConstraint("ck_stock_movements_order_sync", "order_sync IN (0, 1, 2, 3)");
                });

            migrationBuilder.CreateTable(
                name: "storage_locations",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_checked_in = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    volume_m3 = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    street1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street2 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    fax = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_repair = table.Column<bool>(type: "boolean", nullable: false),
                    is_bonded = table.Column<bool>(type: "boolean", nullable: false),
                    is_free_zone = table.Column<bool>(type: "boolean", nullable: false),
                    is_reserved = table.Column<bool>(type: "boolean", nullable: false),
                    length_m = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    breadth_m = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    height_m = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    is_rented = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_mapping_id = table.Column<int>(type: "integer", nullable: true),
                    legacy_element_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_storage_locations", x => x.id);
                    table.CheckConstraint("ck_storage_locations_kind", "kind BETWEEN 1 AND 6");
                });

            migrationBuilder.CreateTable(
                name: "warehouse_counters",
                schema: "warehouse",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warehouse_counters", x => new { x.tenant_id, x.key });
                });

            migrationBuilder.CreateTable(
                name: "inventory_counts",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    serial_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    counted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    counted_by_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    counted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_counts", x => x.id);
                    table.CheckConstraint("ck_inventory_counts_status", "status IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "fk_inventory_counts_inventory_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "warehouse",
                        principalTable: "inventory_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "inventory_lines",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counted_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    move_kind = table.Column<int>(type: "integer", nullable: true),
                    system_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    corrected_quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_lines", x => x.id);
                    table.CheckConstraint("ck_inventory_lines_status", "status IN (2, 3)");
                    table.ForeignKey(
                        name: "fk_inventory_lines_inventory_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "warehouse",
                        principalTable: "inventory_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rent_account_lines",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    returned_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    entered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    closed_reason = table.Column<int>(type: "integer", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by_invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_invoiced_through = table.Column<DateOnly>(type: "date", nullable: true),
                    last_invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_billed_through = table.Column<DateOnly>(type: "date", nullable: true),
                    item_group_type_number = table.Column<int>(type: "integer", nullable: false),
                    is_warehouse_rent = table.Column<bool>(type: "boolean", nullable: false),
                    has_serial_numbers = table.Column<bool>(type: "boolean", nullable: false),
                    order_number = table.Column<int>(type: "integer", nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: false),
                    task_number = table.Column<int>(type: "integer", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dossier_number = table.Column<long>(type: "bigint", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scheduling_department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_order_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    transferred_from_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transferred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    entry_count = table.Column<int>(type: "integer", nullable: false),
                    sale_count = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_rent_account_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_rent_account_lines_rent_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "warehouse",
                        principalTable: "rent_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rent_history_entries",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    export_key = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number = table.Column<int>(type: "integer", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dossier_number = table.Column<long>(type: "bigint", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    returned_quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    balance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    task_date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    exported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    export_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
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
                    table.PrimaryKey("pk_rent_history_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_rent_history_entries_rent_history_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "warehouse",
                        principalTable: "rent_history_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rent_transfer_steps",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    source_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    new_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    new_order_number = table.Column<int>(type: "integer", nullable: true),
                    line_ids = table.Column<string>(type: "jsonb", nullable: false),
                    position_ids = table.Column<string>(type: "jsonb", nullable: false),
                    checklist_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    moved_count = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_rent_transfer_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_rent_transfer_steps_rent_transfers_transfer_id",
                        column: x => x.transfer_id,
                        principalSchema: "warehouse",
                        principalTable: "rent_transfers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "storage_location_shares",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_storage_location_shares", x => x.id);
                    table.ForeignKey(
                        name: "fk_storage_location_shares_storage_locations_location_id",
                        column: x => x.location_id,
                        principalSchema: "warehouse",
                        principalTable: "storage_locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rent_journal_entries",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    move_type = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "text", nullable: false),
                    value_date = table.Column<DateOnly>(type: "date", nullable: false),
                    moved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_recorded_in_history = table.Column<bool>(type: "boolean", nullable: false),
                    history_run_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_rent_journal_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_rent_journal_entries_rent_account_lines_line_id",
                        column: x => x.line_id,
                        principalSchema: "warehouse",
                        principalTable: "rent_account_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_counts_run_id",
                schema: "warehouse",
                table: "inventory_counts",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_counts_run_id_serial_number",
                schema: "warehouse",
                table: "inventory_counts",
                columns: new[] { "run_id", "serial_number" },
                unique: true,
                filter: "serial_number <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_counts_tenant_id_legacy_id",
                schema: "warehouse",
                table: "inventory_counts",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_lines_run_id_location_id_item_id",
                schema: "warehouse",
                table: "inventory_lines",
                columns: new[] { "run_id", "location_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inventory_lines_tenant_id_legacy_id",
                schema: "warehouse",
                table: "inventory_lines",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_runs_tenant_id_department_id",
                schema: "warehouse",
                table: "inventory_runs",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_runs_tenant_id_legacy_id",
                schema: "warehouse",
                table: "inventory_runs",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inventory_runs_tenant_id_number",
                schema: "warehouse",
                table: "inventory_runs",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_location_occupancies_location_id",
                schema: "warehouse",
                table: "location_occupancies",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_location_occupancies_tenant_id_legacy_goods_id",
                schema: "warehouse",
                table: "location_occupancies",
                columns: new[] { "tenant_id", "legacy_goods_id" },
                unique: true,
                filter: "legacy_goods_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_account_id_tenant_id",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "account_id", "tenant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_auto_close",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "id" },
                filter: "position_id IS NOT NULL AND item_group_type_number = 3 AND is_warehouse_rent = false AND has_serial_numbers = false AND quantity > returned_quantity");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_history",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "id" },
                filter: "is_closed = false AND position_id IS NOT NULL AND item_group_type_number = 3 AND is_warehouse_rent = false AND quantity > returned_quantity");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_open_id",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "id" },
                filter: "is_closed = false");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_open_order_date",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "order_date" },
                descending: new[] { false, true },
                filter: "is_closed = false");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_tenant_id_dossier_number",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "dossier_number" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_tenant_id_item_id",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_tenant_id_legacy_id",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_tenant_id_order_id",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_tenant_id_order_number",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "order_number" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_tenant_id_task_id_item_id",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "task_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_account_lines_unsettled_account",
                schema: "warehouse",
                table: "rent_account_lines",
                columns: new[] { "tenant_id", "account_id" },
                filter: "quantity <> returned_quantity");

            migrationBuilder.CreateIndex(
                name: "ix_rent_accounts_tenant_id_legacy_id",
                schema: "warehouse",
                table: "rent_accounts",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_rent_accounts_customer_kind",
                schema: "warehouse",
                table: "rent_accounts",
                columns: new[] { "tenant_id", "customer_id", "kind" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_rent_history_entries_pending",
                schema: "warehouse",
                table: "rent_history_entries",
                columns: new[] { "tenant_id", "export_key" },
                filter: "exported_at IS NULL")
                .Annotation("Npgsql:IndexInclude", new[] { "kind", "task_date_from", "created_at", "department_id", "run_id", "is_deleted" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_history_entries_run_id",
                schema: "warehouse",
                table: "rent_history_entries",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ux_rent_history_entries_export_key",
                schema: "warehouse",
                table: "rent_history_entries",
                columns: new[] { "tenant_id", "export_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rent_history_runs_run_date",
                schema: "warehouse",
                table: "rent_history_runs",
                columns: new[] { "tenant_id", "run_date" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_rent_journal_entries_line_id_value_date",
                schema: "warehouse",
                table: "rent_journal_entries",
                columns: new[] { "line_id", "value_date" });

            migrationBuilder.CreateIndex(
                name: "ix_rent_journal_entries_movement",
                schema: "warehouse",
                table: "rent_journal_entries",
                columns: new[] { "tenant_id", "movement_id" },
                filter: "movement_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rent_journal_entries_tenant_id_legacy_id",
                schema: "warehouse",
                table: "rent_journal_entries",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rent_journal_entries_unrecorded_sales",
                schema: "warehouse",
                table: "rent_journal_entries",
                columns: new[] { "tenant_id", "line_id" },
                filter: "is_recorded_in_history = false AND kind IN (3, 4)");

            migrationBuilder.CreateIndex(
                name: "ix_rent_transfer_steps_transfer_id_sequence",
                schema: "warehouse",
                table: "rent_transfer_steps",
                columns: new[] { "transfer_id", "sequence" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_rent_transfers_tenant_id_source_dossier_id",
                schema: "warehouse",
                table: "rent_transfers",
                columns: new[] { "tenant_id", "source_dossier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_balances_tenant_id_item_id",
                schema: "warehouse",
                table: "stock_balances",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_balances_tenant_id_location_id_item_id",
                schema: "warehouse",
                table: "stock_balances",
                columns: new[] { "tenant_id", "location_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_order_sync_booked_at",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "order_sync", "booked_at" },
                filter: "order_sync = 1");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_position_id",
                schema: "warehouse",
                table: "stock_movements",
                column: "position_id",
                filter: "position_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_booking_id_line_number",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "booking_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_from_location_id",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "from_location_id" },
                filter: "from_location_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_item_id_value_date",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "item_id", "value_date" })
                .Annotation("Npgsql:IndexInclude", new[] { "kind", "quantity" });

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_legacy_id",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_order_id",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "order_id" },
                filter: "order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_to_location_id",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "to_location_id" },
                filter: "to_location_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_id_value_date",
                schema: "warehouse",
                table: "stock_movements",
                columns: new[] { "tenant_id", "value_date" });

            migrationBuilder.CreateIndex(
                name: "ix_storage_location_shares_location_id_department_id",
                schema: "warehouse",
                table: "storage_location_shares",
                columns: new[] { "location_id", "department_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_storage_location_shares_tenant_id_department_id",
                schema: "warehouse",
                table: "storage_location_shares",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_storage_locations_tenant_id_department_id",
                schema: "warehouse",
                table: "storage_locations",
                columns: new[] { "tenant_id", "department_id" },
                filter: "kind = 1");

            migrationBuilder.CreateIndex(
                name: "ix_storage_locations_tenant_id_kind",
                schema: "warehouse",
                table: "storage_locations",
                columns: new[] { "tenant_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_storage_locations_tenant_id_legacy_mapping_id",
                schema: "warehouse",
                table: "storage_locations",
                columns: new[] { "tenant_id", "legacy_mapping_id" },
                unique: true,
                filter: "legacy_mapping_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_storage_locations_tenant_id_parent_id",
                schema: "warehouse",
                table: "storage_locations",
                columns: new[] { "tenant_id", "parent_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inventory_counts",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "inventory_lines",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "location_occupancies",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_history_entries",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_journal_entries",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_transfer_steps",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "stock_balances",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "storage_location_shares",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "warehouse_counters",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "inventory_runs",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_history_runs",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_account_lines",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_transfers",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "storage_locations",
                schema: "warehouse");

            migrationBuilder.DropTable(
                name: "rent_accounts",
                schema: "warehouse");
        }
    }
}
