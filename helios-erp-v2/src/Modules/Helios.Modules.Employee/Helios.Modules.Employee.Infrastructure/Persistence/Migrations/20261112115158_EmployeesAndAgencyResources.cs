using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Employee.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeesAndAgencyResources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agency_employees",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_number = table.Column<int>(type: "integer", nullable: false),
                    agency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    agency_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone_private = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    phone_business = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    remarks = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    license_type = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_internal = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_agency_employees", x => x.id);
                    table.ForeignKey(
                        name: "fk_agency_employees_agencies_agency_id",
                        column: x => x.agency_id,
                        principalSchema: "employee",
                        principalTable: "agencies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_agency_employees_functions_function_id",
                        column: x => x.function_id,
                        principalSchema: "employee",
                        principalTable: "functions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "agency_vehicles",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    agency_id = table.Column<Guid>(type: "uuid", nullable: true),
                    agency_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    license_type = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_internal = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_agency_vehicles", x => x.id);
                    table.ForeignKey(
                        name: "fk_agency_vehicles_agencies_agency_id",
                        column: x => x.agency_id,
                        principalSchema: "employee",
                        principalTable: "agencies",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_agency_vehicles_functions_function_id",
                        column: x => x.function_id,
                        principalSchema: "employee",
                        principalTable: "functions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_members",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    employee_type = table.Column<int>(type: "integer", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    personnel_number = table.Column<int>(type: "integer", nullable: false),
                    batch_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    salutation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    last_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    first_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    short_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    address_supplement = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    street1 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    street2 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    street3 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    street4 = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    zip_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    city = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone_private = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    phone_business = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    fax = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    mobile = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    designation = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    date_of_birth = table.Column<DateOnly>(type: "date", nullable: true),
                    date_of_joining = table.Column<DateOnly>(type: "date", nullable: true),
                    date_of_leaving = table.Column<DateOnly>(type: "date", nullable: true),
                    remarks = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    legacy_address_id = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_staff_members", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agency_employee_periods",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    agency_employee_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agency_employee_periods", x => x.id);
                    table.ForeignKey(
                        name: "fk_agency_employee_periods_agency_employees_agency_employee_id",
                        column: x => x.agency_employee_id,
                        principalSchema: "employee",
                        principalTable: "agency_employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "agency_vehicle_periods",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    agency_vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date_from = table.Column<DateOnly>(type: "date", nullable: false),
                    date_to = table.Column<DateOnly>(type: "date", nullable: false),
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
                    table.PrimaryKey("pk_agency_vehicle_periods", x => x.id);
                    table.ForeignKey(
                        name: "fk_agency_vehicle_periods_agency_vehicles_agency_vehicle_id",
                        column: x => x.agency_vehicle_id,
                        principalSchema: "employee",
                        principalTable: "agency_vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_member_leaves",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    staff_member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    leave_date = table.Column<DateOnly>(type: "date", nullable: false),
                    time_from = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    time_to = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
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
                    table.PrimaryKey("pk_staff_member_leaves", x => x.id);
                    table.ForeignKey(
                        name: "fk_staff_member_leaves_staff_members_staff_member_id",
                        column: x => x.staff_member_id,
                        principalSchema: "employee",
                        principalTable: "staff_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_member_licenses",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    license_type = table.Column<int>(type: "integer", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    staff_member_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_member_licenses", x => x.id);
                    table.ForeignKey(
                        name: "fk_staff_member_licenses_staff_members_staff_member_id",
                        column: x => x.staff_member_id,
                        principalSchema: "employee",
                        principalTable: "staff_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "staff_member_qualifications",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    function_id = table.Column<Guid>(type: "uuid", nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    staff_member_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_member_qualifications", x => x.id);
                    table.ForeignKey(
                        name: "fk_staff_member_qualifications_functions_function_id",
                        column: x => x.function_id,
                        principalSchema: "employee",
                        principalTable: "functions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_member_qualifications_staff_members_staff_member_id",
                        column: x => x.staff_member_id,
                        principalSchema: "employee",
                        principalTable: "staff_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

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

            migrationBuilder.CreateIndex(
                name: "ix_agency_employees_agency_id",
                schema: "employee",
                table: "agency_employees",
                column: "agency_id");

            migrationBuilder.CreateIndex(
                name: "ix_agency_employees_function_id",
                schema: "employee",
                table: "agency_employees",
                column: "function_id");

            migrationBuilder.CreateIndex(
                name: "ix_agency_employees_tenant_id_agency_id",
                schema: "employee",
                table: "agency_employees",
                columns: new[] { "tenant_id", "agency_id" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employees_tenant_id_department_id",
                schema: "employee",
                table: "agency_employees",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_employees_tenant_id_employee_number",
                schema: "employee",
                table: "agency_employees",
                columns: new[] { "tenant_id", "employee_number" },
                unique: true,
                filter: "employee_number > 0");

            migrationBuilder.CreateIndex(
                name: "ix_agency_employees_tenant_id_legacy_id",
                schema: "employee",
                table: "agency_employees",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicle_periods_agency_vehicle_id",
                schema: "employee",
                table: "agency_vehicle_periods",
                column: "agency_vehicle_id");

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicle_periods_tenant_id_agency_vehicle_id_date_from",
                schema: "employee",
                table: "agency_vehicle_periods",
                columns: new[] { "tenant_id", "agency_vehicle_id", "date_from" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicle_periods_tenant_id_date_from_date_to",
                schema: "employee",
                table: "agency_vehicle_periods",
                columns: new[] { "tenant_id", "date_from", "date_to" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicle_periods_tenant_id_legacy_id",
                schema: "employee",
                table: "agency_vehicle_periods",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicles_agency_id",
                schema: "employee",
                table: "agency_vehicles",
                column: "agency_id");

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicles_function_id",
                schema: "employee",
                table: "agency_vehicles",
                column: "function_id");

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicles_tenant_id_agency_id",
                schema: "employee",
                table: "agency_vehicles",
                columns: new[] { "tenant_id", "agency_id" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicles_tenant_id_function_id",
                schema: "employee",
                table: "agency_vehicles",
                columns: new[] { "tenant_id", "function_id" });

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicles_tenant_id_legacy_id",
                schema: "employee",
                table: "agency_vehicles",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_agency_vehicles_tenant_id_number",
                schema: "employee",
                table: "agency_vehicles",
                columns: new[] { "tenant_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_leaves_staff_member_id",
                schema: "employee",
                table: "staff_member_leaves",
                column: "staff_member_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_leaves_tenant_id_leave_date",
                schema: "employee",
                table: "staff_member_leaves",
                columns: new[] { "tenant_id", "leave_date" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_leaves_tenant_id_legacy_id",
                schema: "employee",
                table: "staff_member_leaves",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_leaves_tenant_id_staff_member_id_leave_date",
                schema: "employee",
                table: "staff_member_leaves",
                columns: new[] { "tenant_id", "staff_member_id", "leave_date" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_licenses_kind_license_type",
                schema: "employee",
                table: "staff_member_licenses",
                columns: new[] { "kind", "license_type" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_licenses_legacy_id",
                schema: "employee",
                table: "staff_member_licenses",
                column: "legacy_id",
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_licenses_staff_member_id_kind_license_type",
                schema: "employee",
                table: "staff_member_licenses",
                columns: new[] { "staff_member_id", "kind", "license_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_qualifications_function_id",
                schema: "employee",
                table: "staff_member_qualifications",
                column: "function_id");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_qualifications_legacy_id",
                schema: "employee",
                table: "staff_member_qualifications",
                column: "legacy_id",
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_member_qualifications_staff_member_id_function_id",
                schema: "employee",
                table: "staff_member_qualifications",
                columns: new[] { "staff_member_id", "function_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_tenant_id_department_id",
                schema: "employee",
                table: "staff_members",
                columns: new[] { "tenant_id", "department_id" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_tenant_id_last_name_first_name",
                schema: "employee",
                table: "staff_members",
                columns: new[] { "tenant_id", "last_name", "first_name" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_tenant_id_legacy_id",
                schema: "employee",
                table: "staff_members",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_members_tenant_id_personnel_number",
                schema: "employee",
                table: "staff_members",
                columns: new[] { "tenant_id", "personnel_number" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agency_employee_periods",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "agency_vehicle_periods",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "staff_member_leaves",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "staff_member_licenses",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "staff_member_qualifications",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "agency_employees",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "agency_vehicles",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "staff_members",
                schema: "employee");
        }
    }
}
