using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserAndMembershipDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "abacus_number",
                schema: "system_admin",
                table: "users",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "can_edit_invoice_value_date",
                schema: "system_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "can_lock_customers",
                schema: "system_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "can_transfer_orders",
                schema: "system_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "city",
                schema: "system_admin",
                table: "users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "fax",
                schema: "system_admin",
                table: "users",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "initials",
                schema: "system_admin",
                table: "users",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "is_field_staff",
                schema: "system_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_middleman",
                schema: "system_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "job_function",
                schema: "system_admin",
                table: "users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "management_level",
                schema: "system_admin",
                table: "users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "system_admin",
                table: "users",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "postal_code",
                schema: "system_admin",
                table: "users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "street",
                schema: "system_admin",
                table: "users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "website",
                schema: "system_admin",
                table: "users",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "printer1",
                schema: "system_admin",
                table: "memberships",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "printer2",
                schema: "system_admin",
                table: "memberships",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "printer3",
                schema: "system_admin",
                table: "memberships",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "abacus_number",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "can_edit_invoice_value_date",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "can_lock_customers",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "can_transfer_orders",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "city",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "fax",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "initials",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "is_field_staff",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "is_middleman",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "job_function",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "management_level",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "postal_code",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "street",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "website",
                schema: "system_admin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "printer1",
                schema: "system_admin",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "printer2",
                schema: "system_admin",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "printer3",
                schema: "system_admin",
                table: "memberships");
        }
    }
}
