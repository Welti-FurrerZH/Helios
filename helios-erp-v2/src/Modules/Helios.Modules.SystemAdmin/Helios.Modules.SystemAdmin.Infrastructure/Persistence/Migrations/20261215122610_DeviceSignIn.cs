using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeviceSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "device_pin_hash",
                schema: "system_admin",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "device_pin_must_change",
                schema: "system_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "device_pin_set_at",
                schema: "system_admin",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "device_id",
                schema: "system_admin",
                table: "sessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sign_in_devices",
                schema: "system_admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    serial_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    secret_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    enrollment_code_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    enrollment_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    enrolled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_blocked = table.Column<bool>(type: "boolean", nullable: false),
                    blocked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_user_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_sign_in_devices", x => x.id);
                    table.ForeignKey(
                        name: "fk_sign_in_devices_users_last_user_id",
                        column: x => x.last_user_id,
                        principalSchema: "system_admin",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_users_abacus_number",
                schema: "system_admin",
                table: "users",
                column: "abacus_number",
                filter: "abacus_number IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sessions_device_id_expires_at",
                schema: "system_admin",
                table: "sessions",
                columns: new[] { "device_id", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_devices_enrollment_code_hash",
                schema: "system_admin",
                table: "sign_in_devices",
                column: "enrollment_code_hash",
                unique: true,
                filter: "enrollment_code_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_devices_last_user_id",
                schema: "system_admin",
                table: "sign_in_devices",
                column: "last_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_devices_secret_hash",
                schema: "system_admin",
                table: "sign_in_devices",
                column: "secret_hash",
                unique: true,
                filter: "secret_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sign_in_devices_tenant_id_name",
                schema: "system_admin",
                table: "sign_in_devices",
                columns: new[] { "tenant_id", "name" },
                filter: "is_deleted = false");

            migrationBuilder.AddForeignKey(
                name: "fk_sessions_sign_in_devices_device_id",
                schema: "system_admin",
                table: "sessions",
                column: "device_id",
                principalSchema: "system_admin",
                principalTable: "sign_in_devices",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_sessions_sign_in_devices_device_id",
                schema: "system_admin",
                table: "sessions");

            migrationBuilder.DropTable(
                name: "sign_in_devices",
                schema: "system_admin");

            migrationBuilder.DropIndex(
                name: "ix_users_abacus_number",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_sessions_device_id_expires_at",
                schema: "system_admin",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "device_pin_hash",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "device_pin_must_change",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "device_pin_set_at",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "device_id",
                schema: "system_admin",
                table: "sessions");
        }
    }
}
