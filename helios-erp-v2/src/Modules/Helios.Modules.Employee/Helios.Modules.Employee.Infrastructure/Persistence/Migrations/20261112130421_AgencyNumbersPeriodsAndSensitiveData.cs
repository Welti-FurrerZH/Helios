using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Employee.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgencyNumbersPeriodsAndSensitiveData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_agency_employee_periods_agency_employees_agency_employee_id",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_agency_employee_id_date_from_date_to",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_date_from_date_to",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_legacy_id",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "revision",
                schema: "employee",
                table: "agency_employees");

            migrationBuilder.AddColumn<bool>(
                name: "has_good_conduct_certificate",
                schema: "employee",
                table: "staff_members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "holiday_balance",
                schema: "employee",
                table: "staff_members",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "salary_type",
                schema: "employee",
                table: "staff_members",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "leave_reason",
                schema: "employee",
                table: "staff_member_leaves",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "employee",
                table: "agency_employee_periods",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "created_by",
                schema: "employee",
                table: "agency_employee_periods",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                schema: "employee",
                table: "agency_employee_periods",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "deleted_by",
                schema: "employee",
                table: "agency_employee_periods",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_deleted",
                schema: "employee",
                table: "agency_employee_periods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "modified_at",
                schema: "employee",
                table: "agency_employee_periods",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "modified_by",
                schema: "employee",
                table: "agency_employee_periods",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                schema: "employee",
                table: "agency_employee_periods",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "employee",
                table: "agency_employee_periods",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            // Von Hand: Die bestehenden Zeiträume erhalten Mandant und Anlage-Angaben ihres Agenturmitarbeiters,
            // bevor der eindeutige Index auf (tenant_id, legacy_id) entsteht.
            migrationBuilder.Sql(
                """
                UPDATE employee.agency_employee_periods p
                SET tenant_id = e.tenant_id, created_at = e.created_at, created_by = e.created_by
                FROM employee.agency_employees e
                WHERE e.id = p.agency_employee_id;
                """);

            migrationBuilder.CreateTable(
                name: "agency_resource_counters",
                schema: "employee",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agency_resource_counters", x => x.tenant_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_agency_employee_id",
                schema: "employee",
                table: "agency_employee_periods",
                column: "agency_employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_tenant_id_agency_employee_id_date_f~",
                schema: "employee",
                table: "agency_employee_periods",
                columns: new[] { "tenant_id", "agency_employee_id", "date_from" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_tenant_id_date_from_date_to",
                schema: "employee",
                table: "agency_employee_periods",
                columns: new[] { "tenant_id", "date_from", "date_to" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_tenant_id_legacy_id",
                schema: "employee",
                table: "agency_employee_periods",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_agency_employee_periods_agency_employees_agency_employee_id",
                schema: "employee",
                table: "agency_employee_periods",
                column: "agency_employee_id",
                principalSchema: "employee",
                principalTable: "agency_employees",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_agency_employee_periods_agency_employees_agency_employee_id",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropTable(
                name: "agency_resource_counters",
                schema: "employee");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_agency_employee_id",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_tenant_id_agency_employee_id_date_f~",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_tenant_id_date_from_date_to",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropIndex(
                name: "ix_agency_employee_periods_tenant_id_legacy_id",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "has_good_conduct_certificate",
                schema: "employee",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "holiday_balance",
                schema: "employee",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "salary_type",
                schema: "employee",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "leave_reason",
                schema: "employee",
                table: "staff_member_leaves");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "deleted_by",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "is_deleted",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "modified_at",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "modified_by",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "employee",
                table: "agency_employee_periods");

            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "employee",
                table: "agency_employees",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_agency_employee_id_date_from_date_to",
                schema: "employee",
                table: "agency_employee_periods",
                columns: new[] { "agency_employee_id", "date_from", "date_to" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_date_from_date_to",
                schema: "employee",
                table: "agency_employee_periods",
                columns: new[] { "date_from", "date_to" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employee_periods_legacy_id",
                schema: "employee",
                table: "agency_employee_periods",
                column: "legacy_id",
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_agency_employee_periods_agency_employees_agency_employee_id",
                schema: "employee",
                table: "agency_employee_periods",
                column: "agency_employee_id",
                principalSchema: "employee",
                principalTable: "agency_employees",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
