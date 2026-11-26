using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OffersCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "offer_carriers",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    carrier_type_number = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    shipping_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    shipping_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    duration = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    volume_m3 = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    volume_cuft = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight_cuft = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight_kg = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    weight_lbs = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    collis_count = table.Column<int>(type: "integer", nullable: false),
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
                    is_print = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_approved = table.Column<bool>(type: "boolean", nullable: false),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("pk_offer_carriers", x => x.id);
                    table.CheckConstraint("ck_offer_carriers_carrier_type_number", "carrier_type_number >= 0");
                    table.CheckConstraint("ck_offer_carriers_counts", "collis_count >= 0 AND liftvan_count >= 0 AND skybox_count >= 0");
                    table.CheckConstraint("ck_offer_carriers_sort_order", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "offer_events",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    details = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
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
                    table.PrimaryKey("pk_offer_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "offer_number_counters",
                schema: "quotation",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counter_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_number_counters", x => new { x.tenant_id, x.counter_name });
                });

            migrationBuilder.CreateTable(
                name: "offer_positions",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    item_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    unit_number = table.Column<int>(type: "integer", nullable: false),
                    is_discount_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    is_flat_price = table.Column<bool>(type: "boolean", nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    period = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_offer_positions", x => x.id);
                    table.CheckConstraint("ck_offer_positions_kind", "kind IN (0, 1, 2, 3, 4, 6, 7, 31)");
                });

            migrationBuilder.CreateTable(
                name: "offer_totals",
                schema: "quotation",
                columns: table => new
                {
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subtotal_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_excl_vat = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    total_incl_vat = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    subtotal_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_excl_vat_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    option_total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    option_total_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    lines_without_vat_code = table.Column<int>(type: "integer", nullable: false),
                    vat_codes_without_rate = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    calculated_currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    calculated_exchange_rate = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    calculated_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    is_legacy_snapshot = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_offer_totals", x => x.offer_id);
                });

            migrationBuilder.CreateTable(
                name: "offers",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    edition_number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status_number = table.Column<int>(type: "integer", nullable: false),
                    decline_reason_number = table.Column<int>(type: "integer", nullable: true),
                    decline_text = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    offer_date = table.Column<DateOnly>(type: "date", nullable: false),
                    first_contact_date = table.Column<DateOnly>(type: "date", nullable: true),
                    is_survey_required = table.Column<bool>(type: "boolean", nullable: false),
                    survey_date = table.Column<DateOnly>(type: "date", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    clerk_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consultant_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_agent_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_agent_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_agent_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_agent_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_agent_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_agent_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contact_person1 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    contact_person2 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    contact_phone1 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contact_phone2 = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contact_mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contact_fax = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contact_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    reachable_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    reachable_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    contact_type_number = table.Column<int>(type: "integer", nullable: false),
                    delivery_type_number = table.Column<int>(type: "integer", nullable: false),
                    payment_term_number = table.Column<int>(type: "integer", nullable: false),
                    reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    volume_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    object_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    cleaning_company_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cleaning_status_number = table.Column<int>(type: "integer", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    exchange_rate = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    is_flat_rate = table.Column<bool>(type: "boolean", nullable: false),
                    flat_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    flat_total_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    intro_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    our_services_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    your_services_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    special_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    remarks_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    closing_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    freight_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    internal_notes = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    follow_up_of_offer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    follow_up_sequence = table.Column<int>(type: "integer", nullable: true),
                    followed_up_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ordered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("pk_offers", x => x.id);
                    table.CheckConstraint("ck_offers_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
                    table.CheckConstraint("ck_offers_exchange_rate", "exchange_rate > 0");
                    table.CheckConstraint("ck_offers_language", "language IN ('de', 'fr', 'it', 'en')");
                });

            migrationBuilder.CreateTable(
                name: "offer_calculation_lines",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    template_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    agent_customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    exchange_rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    calc_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    price_foreign = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    margin_percent = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    margin_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_margin_percent_manual = table.Column<bool>(type: "boolean", nullable: false),
                    is_margin_amount_manual = table.Column<bool>(type: "boolean", nullable: false),
                    sales_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    sales_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vat_rate_percent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actual_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    actual_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    is_included = table.Column<bool>(type: "boolean", nullable: false),
                    cost_source = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    carrier_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_calculation_lines", x => x.id);
                    table.CheckConstraint("ck_offer_calculation_lines_kind", "kind IN (0, 1, 2)");
                    table.ForeignKey(
                        name: "fk_offer_calculation_lines_offer_carriers_carrier_id",
                        column: x => x.carrier_id,
                        principalSchema: "quotation",
                        principalTable: "offer_carriers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "offer_carrier_totals",
                schema: "quotation",
                columns: table => new
                {
                    carrier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    margin_override_kind = table.Column<int>(type: "integer", nullable: false),
                    margin_override_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cost_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    cost_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    margin_percent = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    margin_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sales_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    extras_sales_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_carrier_totals", x => x.carrier_id);
                    table.ForeignKey(
                        name: "fk_offer_carrier_totals_offer_carriers_carrier_id",
                        column: x => x.carrier_id,
                        principalSchema: "quotation",
                        principalTable: "offer_carriers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "offer_vat_totals",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_vat_totals", x => x.id);
                    table.ForeignKey(
                        name: "fk_offer_vat_totals_offer_totals_offer_id",
                        column: x => x.offer_id,
                        principalSchema: "quotation",
                        principalTable: "offer_totals",
                        principalColumn: "offer_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "offer_stages",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    description_text = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: true),
                    date_to = table.Column<DateOnly>(type: "date", nullable: true),
                    time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    date_time_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    is_option = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_offer_stages", x => x.id);
                    table.ForeignKey(
                        name: "fk_offer_stages_offers_offer_id",
                        column: x => x.offer_id,
                        principalSchema: "quotation",
                        principalTable: "offers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "offer_calculation_line_stages",
                schema: "quotation",
                columns: table => new
                {
                    stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offer_calculation_line_stages", x => new { x.line_id, x.stage_id });
                    table.ForeignKey(
                        name: "fk_offer_calculation_line_stages_offer_calculation_lines_line_~",
                        column: x => x.line_id,
                        principalSchema: "quotation",
                        principalTable: "offer_calculation_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "offer_stage_addresses",
                schema: "quotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    type_number = table.Column<int>(type: "integer", nullable: false),
                    company_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    first_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street2 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    table.PrimaryKey("pk_offer_stage_addresses", x => x.id);
                    table.ForeignKey(
                        name: "fk_offer_stage_addresses_offer_stages_stage_id",
                        column: x => x.stage_id,
                        principalSchema: "quotation",
                        principalTable: "offer_stages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_offer_calculation_line_stages_stage_id",
                schema: "quotation",
                table: "offer_calculation_line_stages",
                column: "stage_id");

            migrationBuilder.CreateIndex(
                name: "ix_offer_calculation_lines_carrier_id_legacy_id",
                schema: "quotation",
                table: "offer_calculation_lines",
                columns: new[] { "carrier_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offer_calculation_lines_carrier_id_sort_order",
                schema: "quotation",
                table: "offer_calculation_lines",
                columns: new[] { "carrier_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_carriers_tenant_id_legacy_id",
                schema: "quotation",
                table: "offer_carriers",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offer_carriers_tenant_id_offer_id_sort_order",
                schema: "quotation",
                table: "offer_carriers",
                columns: new[] { "tenant_id", "offer_id", "sort_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offer_events_tenant_id_offer_id_occurred_at",
                schema: "quotation",
                table: "offer_events",
                columns: new[] { "tenant_id", "offer_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_positions_tenant_id_legacy_id",
                schema: "quotation",
                table: "offer_positions",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offer_positions_tenant_id_offer_id_stage_id",
                schema: "quotation",
                table: "offer_positions",
                columns: new[] { "tenant_id", "offer_id", "stage_id" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offer_stage_addresses_stage_id_sort_order",
                schema: "quotation",
                table: "offer_stage_addresses",
                columns: new[] { "stage_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_offer_stage_addresses_tenant_id_legacy_id",
                schema: "quotation",
                table: "offer_stage_addresses",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offer_stages_offer_id_number",
                schema: "quotation",
                table: "offer_stages",
                columns: new[] { "offer_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offer_stages_tenant_id_legacy_id",
                schema: "quotation",
                table: "offer_stages",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offer_vat_totals_offer_id",
                schema: "quotation",
                table: "offer_vat_totals",
                column: "offer_id");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_address_id",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "address_id" },
                filter: "address_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_clerk_user_id_status_number",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "clerk_user_id", "status_number" });

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_currency_id",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "currency_id" },
                filter: "currency_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_customer_id",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "customer_id" },
                filter: "customer_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_department_id_offer_date",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "department_id", "offer_date" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_follow_up_of_offer_id",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "follow_up_of_offer_id" },
                filter: "follow_up_of_offer_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_legacy_id",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_number",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_offers_tenant_id_offer_date",
                schema: "quotation",
                table: "offers",
                columns: new[] { "tenant_id", "offer_date" },
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "offer_calculation_line_stages",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_carrier_totals",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_events",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_number_counters",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_positions",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_stage_addresses",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_vat_totals",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_calculation_lines",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_stages",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_totals",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offer_carriers",
                schema: "quotation");

            migrationBuilder.DropTable(
                name: "offers",
                schema: "quotation");
        }
    }
}
