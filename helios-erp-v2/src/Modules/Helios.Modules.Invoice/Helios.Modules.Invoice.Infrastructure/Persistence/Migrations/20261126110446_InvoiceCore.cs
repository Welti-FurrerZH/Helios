using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "invoice");

            migrationBuilder.CreateTable(
                name: "invoice_number_counters",
                schema: "invoice",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_number_counters", x => new { x.tenant_id, x.key });
                });

            migrationBuilder.CreateTable(
                name: "invoice_series_runs",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    finalized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("pk_invoice_series_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: true),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    dossier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_dossier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_address_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    address_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    value_date = table.Column<DateOnly>(type: "date", nullable: true),
                    period_end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    payment_term_number = table.Column<int>(type: "integer", nullable: false),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bank_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_slip_kind = table.Column<int>(type: "integer", nullable: false),
                    payment_reference_type = table.Column<int>(type: "integer", nullable: false),
                    payment_reference = table.Column<string>(type: "character varying(27)", maxLength: 27, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    discount2_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    discount3_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    discount4_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    header_text = table.Column<string>(type: "text", nullable: false),
                    footer_text = table.Column<string>(type: "text", nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gross_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    advance_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gross_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    advance_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    rounding_difference = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    is_series = table.Column<bool>(type: "boolean", nullable: false),
                    series_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    finalized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finalized_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    debtor_snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    payment_snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    ledger_export_state = table.Column<int>(type: "integer", nullable: false),
                    ledger_exported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_legacy = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_invoices", x => x.id);
                    table.CheckConstraint("ck_invoices_number", "number IS NULL OR number > 0");
                    table.CheckConstraint("ck_invoices_status", "status IN (35, 40, 45)");
                });

            migrationBuilder.CreateTable(
                name: "invoice_series_run_items",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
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
                    table.PrimaryKey("pk_invoice_series_run_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_series_run_items_invoice_series_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "invoice",
                        principalTable: "invoice_series_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_advance_deductions",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advance_invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_invoice_advance_deductions", x => x.id);
                    table.CheckConstraint("ck_invoice_advance_deductions_other_invoice", "invoice_id <> advance_invoice_id");
                    table.ForeignKey(
                        name: "fk_invoice_advance_deductions_invoices_advance_invoice_id",
                        column: x => x.advance_invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invoice_advance_deductions_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_journal",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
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
                    table.PrimaryKey("pk_invoice_journal", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_journal_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_ledger_exports",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    exported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    external_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_invoice_ledger_exports", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_ledger_exports_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_lines",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_number = table.Column<int>(type: "integer", nullable: false),
                    order_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    order_task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    document_number = table.Column<int>(type: "integer", nullable: false),
                    order_position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    item_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    unit_number = table.Column<int>(type: "integer", nullable: false),
                    is_overwritable = table.Column<bool>(type: "boolean", nullable: false),
                    is_discount_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    is_flat_price = table.Column<bool>(type: "boolean", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    text_block = table.Column<string>(type: "text", nullable: false),
                    ledger_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ledger_account_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vat_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    vat_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    service_date = table.Column<DateOnly>(type: "date", nullable: true),
                    net_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount1_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount2_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount3_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount4_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gross_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount1_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount2_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount3_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount4_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gross_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: true),
                    date_to = table.Column<DateOnly>(type: "date", nullable: true),
                    is_final_invoice = table.Column<bool>(type: "boolean", nullable: false),
                    has_returns = table.Column<bool>(type: "boolean", nullable: false),
                    is_advance = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_invoice_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_lines_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_vat_totals",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vat_code_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    vat_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    base_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_amount_foreign = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_invoice_vat_totals", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_vat_totals_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "invoice_line_periods",
                schema: "invoice",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rent_account_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legacy_rent_account_line_id = table.Column<int>(type: "integer", nullable: true),
                    period = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: false),
                    is_final_invoice = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_invoice_line_periods", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoice_line_periods_invoice_lines_line_id",
                        column: x => x.line_id,
                        principalSchema: "invoice",
                        principalTable: "invoice_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_invoice_line_periods_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "invoice",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_advance_deductions_advance_invoice_id",
                schema: "invoice",
                table: "invoice_advance_deductions",
                column: "advance_invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_advance_deductions_invoice_id_advance_invoice_id",
                schema: "invoice",
                table: "invoice_advance_deductions",
                columns: new[] { "invoice_id", "advance_invoice_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_journal_invoice_id_at",
                schema: "invoice",
                table: "invoice_journal",
                columns: new[] { "invoice_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_ledger_exports_invoice_id",
                schema: "invoice",
                table: "invoice_ledger_exports",
                column: "invoice_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoice_ledger_exports_tenant_id_state_queued_at",
                schema: "invoice",
                table: "invoice_ledger_exports",
                columns: new[] { "tenant_id", "state", "queued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_line_periods_invoice_id",
                schema: "invoice",
                table: "invoice_line_periods",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_line_periods_line_id",
                schema: "invoice",
                table: "invoice_line_periods",
                column: "line_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_line_periods_rent_account_line_id",
                schema: "invoice",
                table: "invoice_line_periods",
                column: "rent_account_line_id",
                filter: "rent_account_line_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_line_periods_tenant_id_legacy_id",
                schema: "invoice",
                table: "invoice_line_periods",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_invoice_id_sequence",
                schema: "invoice",
                table: "invoice_lines",
                columns: new[] { "invoice_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_ledger_account_number",
                schema: "invoice",
                table: "invoice_lines",
                column: "ledger_account_number");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_order_id",
                schema: "invoice",
                table: "invoice_lines",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_order_position_id",
                schema: "invoice",
                table: "invoice_lines",
                column: "order_position_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_order_task_id",
                schema: "invoice",
                table: "invoice_lines",
                column: "order_task_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_tenant_id_legacy_id",
                schema: "invoice",
                table: "invoice_lines",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_lines_tenant_id_vat_code_id",
                schema: "invoice",
                table: "invoice_lines",
                columns: new[] { "tenant_id", "vat_code_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_run_items_invoice_id",
                schema: "invoice",
                table: "invoice_series_run_items",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_run_items_run_id_order_id",
                schema: "invoice",
                table: "invoice_series_run_items",
                columns: new[] { "run_id", "order_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_runs_tenant_id_dossier_id_period_end_date",
                schema: "invoice",
                table: "invoice_series_runs",
                columns: new[] { "tenant_id", "dossier_id", "period_end_date" });

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_runs_tenant_id_legacy_id",
                schema: "invoice",
                table: "invoice_series_runs",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_series_runs_tenant_id_period_end_date",
                schema: "invoice",
                table: "invoice_series_runs",
                columns: new[] { "tenant_id", "period_end_date" });

            migrationBuilder.CreateIndex(
                name: "ux_invoice_series_runs_open",
                schema: "invoice",
                table: "invoice_series_runs",
                columns: new[] { "tenant_id", "dossier_id", "period_end_date" },
                unique: true,
                filter: "state = 0 AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_invoice_vat_totals_invoice_id_vat_code_id_rate_percent",
                schema: "invoice",
                table: "invoice_vat_totals",
                columns: new[] { "invoice_id", "vat_code_id", "rate_percent" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_bank_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "bank_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_currency_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "currency_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_customer_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_department_id_number",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "department_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_dossier_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "dossier_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_finalized_at",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "finalized_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_invoice_date",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "invoice_date" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_legacy_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_number",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "number" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_series_run_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "series_run_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_source_invoice_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "source_invoice_id" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_status",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_vat_code_id",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "vat_code_id" });

            migrationBuilder.CreateIndex(
                name: "ux_invoices_tenant_id_number",
                schema: "invoice",
                table: "invoices",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "number IS NOT NULL AND is_legacy = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_advance_deductions",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_journal",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_ledger_exports",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_line_periods",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_number_counters",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_series_run_items",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_vat_totals",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_lines",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoice_series_runs",
                schema: "invoice");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "invoice");
        }
    }
}
