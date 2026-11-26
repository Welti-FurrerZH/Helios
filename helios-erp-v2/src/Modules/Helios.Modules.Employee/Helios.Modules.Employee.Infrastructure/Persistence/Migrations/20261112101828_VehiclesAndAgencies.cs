using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Employee.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VehiclesAndAgencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agencies",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contact_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    street = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    country_id = table.Column<Guid>(type: "uuid", nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    fax = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    email = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    mail_text = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    send_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_agencies", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vehicles",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_number = table.Column<int>(type: "integer", nullable: false),
                    identity_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    vehicle_setup = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true),
                    function_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deputy_driver_employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_employee_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    deputy_driver_employee_legacy_id = table.Column<int>(type: "integer", nullable: true),
                    default_trailer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    insurance = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    license_plate = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    mileage = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    purchase_date = table.Column<DateOnly>(type: "date", nullable: true),
                    inspection_date = table.Column<DateOnly>(type: "date", nullable: true),
                    remarks = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    seats = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    horse_power = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    emission_standard = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    suspension = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    tare_weight = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    payload = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    total_weight = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    trailer_load = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    train_weight = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    external_length = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    external_width = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    external_height = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    internal_length = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    internal_width = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    internal_height = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    volume = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    hatchback_height = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    lifting_platform = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    lifting_plate_length = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    trailer_coupling_type = table.Column<int>(type: "integer", nullable: true),
                    air_coupling = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    has_trailer_power_outlet = table.Column<bool>(type: "boolean", nullable: false),
                    special_equipment = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    compatible_trailer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    chassis_height = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    has_motorway_sticker = table.Column<bool>(type: "boolean", nullable: false),
                    pallet_count = table.Column<int>(type: "integer", nullable: true),
                    container_count = table.Column<int>(type: "integer", nullable: true),
                    tyre_front_winter = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    tyre_front_summer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    tyre_rear_winter = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    tyre_rear_summer = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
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
                    table.PrimaryKey("pk_vehicles", x => x.id);
                    table.ForeignKey(
                        name: "fk_vehicles_functions_function_id",
                        column: x => x.function_id,
                        principalSchema: "employee",
                        principalTable: "functions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_vehicles_vehicles_default_trailer_id",
                        column: x => x.default_trailer_id,
                        principalSchema: "employee",
                        principalTable: "vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_leaves",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    leave_type = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_vehicle_leaves", x => x.id);
                    table.ForeignKey(
                        name: "fk_vehicle_leaves_vehicles_vehicle_id",
                        column: x => x.vehicle_id,
                        principalSchema: "employee",
                        principalTable: "vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_licenses",
                schema: "employee",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    license_type = table.Column<int>(type: "integer", nullable: false),
                    legacy_id = table.Column<int>(type: "integer", nullable: true),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle_licenses", x => x.id);
                    table.ForeignKey(
                        name: "fk_vehicle_licenses_vehicles_vehicle_id",
                        column: x => x.vehicle_id,
                        principalSchema: "employee",
                        principalTable: "vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agencies_tenant_id_department_id_name_key",
                schema: "employee",
                table: "agencies",
                columns: new[] { "tenant_id", "department_id", "name_key" },
                unique: true,
                filter: "is_deleted = false AND name_key <> ''");

            migrationBuilder.CreateIndex(
                name: "ix_agencies_tenant_id_legacy_id",
                schema: "employee",
                table: "agencies",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_leaves_tenant_id_leave_date",
                schema: "employee",
                table: "vehicle_leaves",
                columns: new[] { "tenant_id", "leave_date" });

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_leaves_tenant_id_legacy_id",
                schema: "employee",
                table: "vehicle_leaves",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_leaves_tenant_id_vehicle_id_leave_date",
                schema: "employee",
                table: "vehicle_leaves",
                columns: new[] { "tenant_id", "vehicle_id", "leave_date" });

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_leaves_vehicle_id",
                schema: "employee",
                table: "vehicle_leaves",
                column: "vehicle_id");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_licenses_legacy_id",
                schema: "employee",
                table: "vehicle_licenses",
                column: "legacy_id",
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_licenses_vehicle_id_license_type",
                schema: "employee",
                table: "vehicle_licenses",
                columns: new[] { "vehicle_id", "license_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vehicles_default_trailer_id",
                schema: "employee",
                table: "vehicles",
                column: "default_trailer_id");

            migrationBuilder.CreateIndex(
                name: "ix_vehicles_function_id",
                schema: "employee",
                table: "vehicles",
                column: "function_id");

            migrationBuilder.CreateIndex(
                name: "ix_vehicles_tenant_id_function_id",
                schema: "employee",
                table: "vehicles",
                columns: new[] { "tenant_id", "function_id" });

            migrationBuilder.CreateIndex(
                name: "ix_vehicles_tenant_id_legacy_id",
                schema: "employee",
                table: "vehicles",
                columns: new[] { "tenant_id", "legacy_id" },
                unique: true,
                filter: "legacy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vehicles_tenant_id_vehicle_number",
                schema: "employee",
                table: "vehicles",
                columns: new[] { "tenant_id", "vehicle_number" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agencies",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "vehicle_leaves",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "vehicle_licenses",
                schema: "employee");

            migrationBuilder.DropTable(
                name: "vehicles",
                schema: "employee");
        }
    }
}
