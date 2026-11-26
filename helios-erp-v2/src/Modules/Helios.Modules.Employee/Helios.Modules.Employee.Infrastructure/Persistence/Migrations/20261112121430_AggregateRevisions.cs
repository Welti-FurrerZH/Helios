using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Employee.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AggregateRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "employee",
                table: "vehicles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "employee",
                table: "staff_members",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "employee",
                table: "agency_employees",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "revision",
                schema: "employee",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "revision",
                schema: "employee",
                table: "staff_members");

            migrationBuilder.DropColumn(
                name: "revision",
                schema: "employee",
                table: "agency_employees");
        }
    }
}
