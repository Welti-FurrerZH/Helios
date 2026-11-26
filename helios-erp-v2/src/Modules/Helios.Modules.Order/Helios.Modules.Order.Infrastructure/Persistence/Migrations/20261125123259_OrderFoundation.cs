using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "orders");

            migrationBuilder.CreateTable(
                name: "order_number_counters",
                schema: "orders",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_number = table.Column<int>(type: "integer", nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_number_counters", x => new { x.tenant_id, x.department_number });
                });

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quotation_version = table.Column<int>(type: "integer", nullable: false),
                    parent_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    order_type_number = table.Column<int>(type: "integer", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_agent_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_agent_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_agent_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_agent_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_agent_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_agent_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    order_date = table.Column<DateOnly>(type: "date", nullable: false),
                    first_contact_date = table.Column<DateOnly>(type: "date", nullable: true),
                    survey_date = table.Column<DateOnly>(type: "date", nullable: true),
                    is_visit_required = table.Column<bool>(type: "boolean", nullable: false),
                    customer_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    external_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_manager_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    responsible_person = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    contact1 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    contact2 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    phone1 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    phone2 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    internal_cost_center = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    reachable_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    reachable_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    contact_type_number = table.Column<int>(type: "integer", nullable: false),
                    delivery_type_number = table.Column<int>(type: "integer", nullable: false),
                    payment_term_number = table.Column<int>(type: "integer", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_flat_rate = table.Column<bool>(type: "boolean", nullable: false),
                    flat_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    flat_total_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    discount2_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    discount3_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    discount4_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    is_cash_invoice = table.Column<bool>(type: "boolean", nullable: false),
                    text_introduction = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    text_our_services = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    text_your_services = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    text_special = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    text_remarks = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    text_closing = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    text_freight = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    internal_notes = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    object_description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    volume = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    cleaning_company_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cleaning_status_number = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_orders_orders_parent_order_id",
                        column: x => x.parent_order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_orders_orders_source_order_id",
                        column: x => x.source_order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_carriers",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    carrier_type_number = table.Column<int>(type: "integer", nullable: false),
                    shipping_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    shipping_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    duration = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    volume_m3 = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    volume_cuft = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight_kg = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight_lbs = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight_cuft = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    piece_count = table.Column<int>(type: "integer", nullable: false),
                    pickup_date = table.Column<DateOnly>(type: "date", nullable: true),
                    delivery_date = table.Column<DateOnly>(type: "date", nullable: true),
                    packing_date = table.Column<DateOnly>(type: "date", nullable: true),
                    airline = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ship_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    awb = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    bill_of_lading_no = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    seal_no = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    container_no = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ets_date = table.Column<DateOnly>(type: "date", nullable: true),
                    ets_city = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    eta_date = table.Column<DateOnly>(type: "date", nullable: true),
                    eta_city = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    chargeable_weight_text = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    motor_vehicle_text = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    liftvan_count = table.Column<int>(type: "integer", nullable: false),
                    skybox_count = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    profit_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    profit_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sell_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sell_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actual_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    actual_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_print = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_approved = table.Column<bool>(type: "boolean", nullable: false),
                    source_carrier_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_order_carriers", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_carriers_order_carriers_source_carrier_id",
                        column: x => x.source_carrier_id,
                        principalSchema: "orders",
                        principalTable: "order_carriers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_carriers_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_claims",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    insurance_reference_no = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    claim_type_number = table.Column<int>(type: "integer", nullable: false),
                    originator_number = table.Column<int>(type: "integer", nullable: false),
                    insurance_type_number = table.Column<int>(type: "integer", nullable: false),
                    franchise_type_number = table.Column<int>(type: "integer", nullable: false),
                    coverage_type_number = table.Column<int>(type: "integer", nullable: false),
                    claim_date = table.Column<DateOnly>(type: "date", nullable: true),
                    insurance_sum = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    claim_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    compensation = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payment_date = table.Column<DateOnly>(type: "date", nullable: true),
                    claim_payment = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status_date = table.Column<DateOnly>(type: "date", nullable: true),
                    status_number = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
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
                    table.PrimaryKey("pk_order_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_claims_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_tasks",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    is_option = table.Column<bool>(type: "boolean", nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: true),
                    date_time_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    depot_time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    depot_time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    customer_time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    customer_time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break_hours = table.Column<decimal>(type: "numeric(10,5)", precision: 10, scale: 5, nullable: false),
                    insurance_number = table.Column<int>(type: "integer", nullable: false),
                    show_in_scheduling = table.Column<bool>(type: "boolean", nullable: false),
                    scheduling_department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_locked = table.Column<bool>(type: "boolean", nullable: false),
                    is_temporarily_scheduled = table.Column<bool>(type: "boolean", nullable: false),
                    is_return = table.Column<bool>(type: "boolean", nullable: false),
                    transfer_status = table.Column<int>(type: "integer", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dispo_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_opportunity_slip = table.Column<bool>(type: "boolean", nullable: false),
                    planned_date = table.Column<DateOnly>(type: "date", nullable: true),
                    description = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    freight = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    volume = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    dispo_remarks = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    heavy_items = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    auxiliary_material = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    assembly = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    packing = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    instructions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    source_task_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_order_tasks", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_tasks_order_tasks_source_task_id",
                        column: x => x.source_task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_tasks_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_totals",
                schema: "orders",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount1_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount2_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount3_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount4_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount1_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount2_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount3_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount4_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    calculated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("pk_order_totals", x => x.order_id);
                    table.ForeignKey(
                        name: "fk_order_totals_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_carrier_calculation_lines",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carrier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    template_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    agent_customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    exchange_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    calc_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    price_foreign = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    margin_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    margin_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_margin_percent_manual = table.Column<bool>(type: "boolean", nullable: false),
                    is_margin_amount_manual = table.Column<bool>(type: "boolean", nullable: false),
                    sales_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    sales_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vat_rate_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actual_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    actual_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_included = table.Column<bool>(type: "boolean", nullable: false),
                    cost_source = table.Column<int>(type: "integer", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_carrier_calculation_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_carrier_calculation_lines_order_carriers_carrier_id",
                        column: x => x.carrier_id,
                        principalSchema: "orders",
                        principalTable: "order_carriers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_claim_journal",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    status_date = table.Column<DateOnly>(type: "date", nullable: true),
                    status_number = table.Column<int>(type: "integer", nullable: false),
                    payment_date = table.Column<DateOnly>(type: "date", nullable: true),
                    claim_payment = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_claim_journal", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_claim_journal_order_claims_claim_id",
                        column: x => x.claim_id,
                        principalSchema: "orders",
                        principalTable: "order_claims",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_positions",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    item_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    unit_number = table.Column<int>(type: "integer", nullable: false),
                    group_type_number = table.Column<int>(type: "integer", nullable: false),
                    is_warehouse_rent = table.Column<bool>(type: "boolean", nullable: false),
                    is_discount_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    is_flat_price = table.Column<bool>(type: "boolean", nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    gross_factor = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    delivered_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount1_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount2_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount3_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount4_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount1_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount2_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount3_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount4_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_type_number = table.Column<int>(type: "integer", nullable: false),
                    room = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    source_position_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_order_positions", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_positions_order_positions_source_position_id",
                        column: x => x.source_position_id,
                        principalSchema: "orders",
                        principalTable: "order_positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_positions_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_positions_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_task_addresses",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    company = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    first_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_line2 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    zip = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    city = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone1 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    phone2 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    floor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    distance = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    elevator = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    remarks = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    print_on_material_slip = table.Column<bool>(type: "boolean", nullable: false),
                    source_address_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_order_task_addresses", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_task_addresses_order_task_addresses_source_address_id",
                        column: x => x.source_address_id,
                        principalSchema: "orders",
                        principalTable: "order_task_addresses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_task_addresses_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_task_assignments",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_kind = table.Column<int>(type: "integer", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: false),
                    depot_time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    depot_time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    customer_time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    customer_time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    is_wish = table.Column<bool>(type: "boolean", nullable: false),
                    is_leader = table.Column<bool>(type: "boolean", nullable: false),
                    is_broken = table.Column<bool>(type: "boolean", nullable: false),
                    schedule_state = table.Column<int>(type: "integer", nullable: false),
                    sms_status = table.Column<int>(type: "integer", nullable: false),
                    sms_remarks = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    alternate_assignment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    agency_order_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_order_task_assignments", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_task_assignments_order_task_assignments_alternate_ass~",
                        column: x => x.alternate_assignment_id,
                        principalSchema: "orders",
                        principalTable: "order_task_assignments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_task_assignments_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_task_requirements",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    license_type_number = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    source_requirement_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_order_task_requirements", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_task_requirements_order_task_requirements_source_requ~",
                        column: x => x.source_requirement_id,
                        principalSchema: "orders",
                        principalTable: "order_task_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_task_requirements_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_order_carrier_calculation_lines_carrier_id",
                schema: "orders",
                table: "order_carrier_calculation_lines",
                column: "carrier_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_carrier_calculation_lines_tenant_id_legacy_id",
                schema: "orders",
                table: "order_carrier_calculation_lines",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_carriers_order_id",
                schema: "orders",
                table: "order_carriers",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_carriers_source_carrier_id",
                schema: "orders",
                table: "order_carriers",
                column: "source_carrier_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_carriers_tenant_id_legacy_id",
                schema: "orders",
                table: "order_carriers",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_claim_journal_claim_id_sequence",
                schema: "orders",
                table: "order_claim_journal",
                columns: new[] { "claim_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_order_claim_journal_tenant_id_legacy_id",
                schema: "orders",
                table: "order_claim_journal",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_claims_order_id",
                schema: "orders",
                table: "order_claims",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_claims_tenant_id_legacy_id",
                schema: "orders",
                table: "order_claims",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_invoice_id",
                schema: "orders",
                table: "order_positions",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_order_id",
                schema: "orders",
                table: "order_positions",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_source_position_id",
                schema: "orders",
                table: "order_positions",
                column: "source_position_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_task_id",
                schema: "orders",
                table: "order_positions",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_positions_tenant_id_legacy_id",
                schema: "orders",
                table: "order_positions",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_addresses_source_address_id",
                schema: "orders",
                table: "order_task_addresses",
                column: "source_address_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_addresses_task_id_sort_order",
                schema: "orders",
                table: "order_task_addresses",
                columns: new[] { "task_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_order_task_addresses_tenant_id_legacy_id",
                schema: "orders",
                table: "order_task_addresses",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_assignments_agency_order_id",
                schema: "orders",
                table: "order_task_assignments",
                column: "agency_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_assignments_alternate_assignment_id",
                schema: "orders",
                table: "order_task_assignments",
                column: "alternate_assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_assignments_resource_kind_resource_id_date_from",
                schema: "orders",
                table: "order_task_assignments",
                columns: new[] { "resource_kind", "resource_id", "date_from" });

            migrationBuilder.CreateIndex(
                name: "ix_order_task_assignments_task_id",
                schema: "orders",
                table: "order_task_assignments",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_assignments_tenant_id_legacy_id",
                schema: "orders",
                table: "order_task_assignments",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_requirements_source_requirement_id",
                schema: "orders",
                table: "order_task_requirements",
                column: "source_requirement_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_requirements_task_id",
                schema: "orders",
                table: "order_task_requirements",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_requirements_tenant_id_legacy_id",
                schema: "orders",
                table: "order_task_requirements",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_tasks_order_id_number",
                schema: "orders",
                table: "order_tasks",
                columns: new[] { "order_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_order_tasks_scheduling_department_id_date_from",
                schema: "orders",
                table: "order_tasks",
                columns: new[] { "scheduling_department_id", "date_from" });

            migrationBuilder.CreateIndex(
                name: "ix_order_tasks_source_task_id",
                schema: "orders",
                table: "order_tasks",
                column: "source_task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_tasks_tenant_id_date_from",
                schema: "orders",
                table: "order_tasks",
                columns: new[] { "tenant_id", "date_from" });

            migrationBuilder.CreateIndex(
                name: "ix_order_tasks_tenant_id_legacy_id",
                schema: "orders",
                table: "order_tasks",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_orders_customer_id",
                schema: "orders",
                table: "orders",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_dossier_id",
                schema: "orders",
                table: "orders",
                column: "dossier_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_parent_order_id",
                schema: "orders",
                table: "orders",
                column: "parent_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_quotation_id",
                schema: "orders",
                table: "orders",
                column: "quotation_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_source_order_id",
                schema: "orders",
                table: "orders",
                column: "source_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_department_id_order_date",
                schema: "orders",
                table: "orders",
                columns: new[] { "tenant_id", "department_id", "order_date" });

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_legacy_id",
                schema: "orders",
                table: "orders",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id_number",
                schema: "orders",
                table: "orders",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_carrier_calculation_lines",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_claim_journal",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_number_counters",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_positions",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_task_addresses",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_task_assignments",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_task_requirements",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_totals",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_carriers",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_claims",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_tasks",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "orders",
                schema: "orders");
        }
    }
}
