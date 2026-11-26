using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PriceListReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                schema: "system_admin",
                table: "departments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                schema: "system_admin",
                table: "companies",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "price_list_id",
                schema: "system_admin",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "price_list_id",
                schema: "system_admin",
                table: "companies");
        }
    }
}
