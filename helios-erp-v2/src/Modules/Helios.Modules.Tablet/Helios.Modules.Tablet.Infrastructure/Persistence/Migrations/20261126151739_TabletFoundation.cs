using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Tablet.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TabletFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "tablet");

            migrationBuilder.CreateSequence<int>(
                name: "file_number_seq",
                schema: "tablet",
                startValue: 200000L);

            migrationBuilder.CreateSequence<int>(
                name: "run_number_seq",
                schema: "tablet",
                startValue: 200000L);

            migrationBuilder.CreateTable(
                name: "attachments",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    media_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.CheckConstraint("ck_attachments_kind", "kind IN (1, 2, 3)");
                });

            migrationBuilder.CreateTable(
                name: "external_keys",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_key = table.Column<int>(type: "integer", nullable: false),
                    is_legacy = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_external_keys", x => x.id);
                    table.CheckConstraint("ck_external_keys_key", "external_key > 0 AND (kind NOT IN (1, 2) OR external_key < 100000)");
                    table.CheckConstraint("ck_external_keys_kind", "kind BETWEEN 1 AND 4");
                });

            migrationBuilder.CreateTable(
                name: "inbound_messages",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    content_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    external_order_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    booked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    signer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    signer2_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    work_start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    work_end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    risk_analysis = table.Column<bool>(type: "boolean", nullable: true),
                    warnings = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("pk_inbound_messages", x => x.id);
                    table.CheckConstraint("ck_inbound_messages_state", "state BETWEEN 1 AND 6");
                });

            migrationBuilder.CreateTable(
                name: "key_counters",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    next_value = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_key_counters", x => x.id);
                    table.CheckConstraint("ck_key_counters_kind", "kind BETWEEN 1 AND 4");
                });

            migrationBuilder.CreateTable(
                name: "known_employee_numbers",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    first_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("pk_known_employee_numbers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbound_files",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_kind = table.Column<int>(type: "integer", nullable: false),
                    file_number = table.Column<int>(type: "integer", nullable: false),
                    file_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: true),
                    content_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    element_count = table.Column<int>(type: "integer", nullable: false),
                    is_dry_run = table.Column<bool>(type: "boolean", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    written_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    picked_up_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_seen_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    error_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("pk_outbound_files", x => x.id);
                    table.CheckConstraint("ck_outbound_files_kind", "file_kind BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_outbound_files_state", "state BETWEEN 1 AND 6");
                });

            migrationBuilder.CreateTable(
                name: "runs",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_number = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    trigger = table.Column<int>(type: "integer", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    remarks = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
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
                    table.PrimaryKey("pk_runs", x => x.id);
                    table.CheckConstraint("ck_runs_kind", "kind BETWEEN 1 AND 6");
                    table.CheckConstraint("ck_runs_state", "state BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_runs_trigger", "\"trigger\" IN (1, 2, 3)");
                });

            migrationBuilder.CreateTable(
                name: "task_transfers",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_order_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    order_number = table.Column<int>(type: "integer", nullable: false),
                    task_number = table.Column<int>(type: "integer", nullable: false),
                    pending_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_sent_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_sent_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    send_count = table.Column<int>(type: "integer", nullable: false),
                    last_return_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_return_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    return_count = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("pk_task_transfers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "transfer_events",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    external_order_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    rule = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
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
                    table.PrimaryKey("pk_transfer_events", x => x.id);
                    table.CheckConstraint("ck_transfer_events_kind", "kind BETWEEN 1 AND 9");
                });

            migrationBuilder.CreateTable(
                name: "inbound_infos",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    info_type = table.Column<int>(type: "integer", nullable: false),
                    question = table.Column<string>(type: "text", nullable: false),
                    answer = table.Column<string>(type: "text", nullable: true),
                    employee_number = table.Column<int>(type: "integer", nullable: true),
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbound_infos", x => x.id);
                    table.ForeignKey(
                        name: "fk_inbound_infos_inbound_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "tablet",
                        principalTable: "inbound_messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "inbound_positions",
                schema: "tablet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    position_type = table.Column<int>(type: "integer", nullable: false),
                    pos_id = table.Column<int>(type: "integer", nullable: true),
                    item_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    resource_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    break_hours = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbound_positions", x => x.id);
                    table.CheckConstraint("ck_inbound_positions_state", "state BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "fk_inbound_positions_inbound_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "tablet",
                        principalTable: "inbound_messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_message_id",
                schema: "tablet",
                table: "attachments",
                column: "message_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachments_tenant_id_task_id_kind_sha256",
                schema: "tablet",
                table: "attachments",
                columns: new[] { "tenant_id", "task_id", "kind", "sha256" },
                unique: true,
                filter: "task_id IS NOT NULL AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_external_keys_tenant_id_kind_entity_id",
                schema: "tablet",
                table: "external_keys",
                columns: new[] { "tenant_id", "kind", "entity_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_external_keys_tenant_id_kind_external_key",
                schema: "tablet",
                table: "external_keys",
                columns: new[] { "tenant_id", "kind", "external_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inbound_infos_message_id_sequence",
                schema: "tablet",
                table: "inbound_infos",
                columns: new[] { "message_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inbound_messages_tenant_id_content_hash",
                schema: "tablet",
                table: "inbound_messages",
                columns: new[] { "tenant_id", "content_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inbound_messages_tenant_id_external_order_id",
                schema: "tablet",
                table: "inbound_messages",
                columns: new[] { "tenant_id", "external_order_id" });

            migrationBuilder.CreateIndex(
                name: "ix_inbound_messages_tenant_id_received_at",
                schema: "tablet",
                table: "inbound_messages",
                columns: new[] { "tenant_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_inbound_messages_tenant_id_state",
                schema: "tablet",
                table: "inbound_messages",
                columns: new[] { "tenant_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_inbound_messages_tenant_id_task_id_received_at",
                schema: "tablet",
                table: "inbound_messages",
                columns: new[] { "tenant_id", "task_id", "received_at" },
                filter: "task_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inbound_positions_message_id_sequence",
                schema: "tablet",
                table: "inbound_positions",
                columns: new[] { "message_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_key_counters_tenant_id_kind",
                schema: "tablet",
                table: "key_counters",
                columns: new[] { "tenant_id", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_known_employee_numbers_tenant_id_number",
                schema: "tablet",
                table: "known_employee_numbers",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbound_files_file_name",
                schema: "tablet",
                table: "outbound_files",
                column: "file_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbound_files_file_number",
                schema: "tablet",
                table: "outbound_files",
                column: "file_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbound_files_run_id",
                schema: "tablet",
                table: "outbound_files",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbound_files_tenant_id_state_file_number",
                schema: "tablet",
                table: "outbound_files",
                columns: new[] { "tenant_id", "state", "file_number" });

            migrationBuilder.CreateIndex(
                name: "ix_outbound_files_tenant_id_written_at",
                schema: "tablet",
                table: "outbound_files",
                columns: new[] { "tenant_id", "written_at" },
                filter: "content IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_runs_run_number",
                schema: "tablet",
                table: "runs",
                column: "run_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_runs_tenant_id_started_at",
                schema: "tablet",
                table: "runs",
                columns: new[] { "tenant_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_runs_tenant_id_state",
                schema: "tablet",
                table: "runs",
                columns: new[] { "tenant_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ux_runs_scheduled_day",
                schema: "tablet",
                table: "runs",
                columns: new[] { "tenant_id", "kind", "business_date" },
                unique: true,
                filter: "\"trigger\" = 1 AND business_date IS NOT NULL AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_task_transfers_tenant_id_external_order_id",
                schema: "tablet",
                table: "task_transfers",
                columns: new[] { "tenant_id", "external_order_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_task_transfers_tenant_id_pending_file_id",
                schema: "tablet",
                table: "task_transfers",
                columns: new[] { "tenant_id", "pending_file_id" },
                filter: "pending_file_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_task_transfers_tenant_id_task_id",
                schema: "tablet",
                table: "task_transfers",
                columns: new[] { "tenant_id", "task_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_transfer_events_run_id_occurred_at",
                schema: "tablet",
                table: "transfer_events",
                columns: new[] { "run_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_transfer_events_tenant_id_task_id_occurred_at",
                schema: "tablet",
                table: "transfer_events",
                columns: new[] { "tenant_id", "task_id", "occurred_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attachments",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "external_keys",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "inbound_infos",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "inbound_positions",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "key_counters",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "known_employee_numbers",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "outbound_files",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "runs",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "task_transfers",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "transfer_events",
                schema: "tablet");

            migrationBuilder.DropTable(
                name: "inbound_messages",
                schema: "tablet");

            migrationBuilder.DropSequence(
                name: "file_number_seq",
                schema: "tablet");

            migrationBuilder.DropSequence(
                name: "run_number_seq",
                schema: "tablet");
        }
    }
}
