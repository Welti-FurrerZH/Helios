using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderFeedback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_position_reports",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    item_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    group_type_number = table.Column<int>(type: "integer", nullable: false),
                    amortized_quantity = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_order_position_reports", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_position_reports_order_positions_position_id",
                        column: x => x.position_id,
                        principalSchema: "orders",
                        principalTable: "order_positions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_position_reports_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_position_reports_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_task_reports",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    is_automatic = table.Column<bool>(type: "boolean", nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: true),
                    time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_order_task_reports", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_task_reports_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_task_reports_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "orders",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_task_report_resources",
                schema: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assignment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resource_kind = table.Column<int>(type: "integer", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: false),
                    time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    hours_worked = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    kilometres = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    break_hours = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_payroll_transferred = table.Column<bool>(type: "boolean", nullable: false),
                    payroll_transferred_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    origin = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_order_task_report_resources", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_task_report_resources_assignment_id",
                        column: x => x.assignment_id,
                        principalSchema: "orders",
                        principalTable: "order_task_assignments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_order_task_report_resources_order_task_reports_report_id",
                        column: x => x.report_id,
                        principalSchema: "orders",
                        principalTable: "order_task_reports",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_order_task_report_resources_order_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "orders",
                        principalTable: "order_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_order_position_reports_order_id",
                schema: "orders",
                table: "order_position_reports",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_position_reports_position_id",
                schema: "orders",
                table: "order_position_reports",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_position_reports_task_id",
                schema: "orders",
                table: "order_position_reports",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_position_reports_tenant_id_legacy_id",
                schema: "orders",
                table: "order_position_reports",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_position_reports_tenant_id_position_id",
                schema: "orders",
                table: "order_position_reports",
                columns: new[] { "tenant_id", "position_id" },
                unique: true,
                filter: "is_deleted = false AND position_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_report_resources_assignment_id",
                schema: "orders",
                table: "order_task_report_resources",
                column: "assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_report_resources_invoice_id",
                schema: "orders",
                table: "order_task_report_resources",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_report_resources_report_id",
                schema: "orders",
                table: "order_task_report_resources",
                column: "report_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_report_resources_task_id",
                schema: "orders",
                table: "order_task_report_resources",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_report_resources_tenant_id_legacy_id",
                schema: "orders",
                table: "order_task_report_resources",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_report_resources_tenant_resource_date",
                schema: "orders",
                table: "order_task_report_resources",
                columns: new[] { "tenant_id", "resource_kind", "resource_id", "date_from" });

            migrationBuilder.CreateIndex(
                name: "ux_order_task_report_resources_report_resource_day",
                schema: "orders",
                table: "order_task_report_resources",
                columns: new[] { "report_id", "resource_kind", "resource_id", "date_from" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_reports_order_id",
                schema: "orders",
                table: "order_task_reports",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_reports_task_id",
                schema: "orders",
                table: "order_task_reports",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_reports_tenant_id_legacy_id",
                schema: "orders",
                table: "order_task_reports",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_order_task_reports_tenant_id_task_id",
                schema: "orders",
                table: "order_task_reports",
                columns: new[] { "tenant_id", "task_id" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_position_reports",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_task_report_resources",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "order_task_reports",
                schema: "orders");
        }
    }
}
