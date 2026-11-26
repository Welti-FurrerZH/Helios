using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Item.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemTranslations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "description_en",
                schema: "item",
                table: "items",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "description_fr",
                schema: "item",
                table: "items",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "description_it",
                schema: "item",
                table: "items",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                schema: "item",
                table: "items",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "name_fr",
                schema: "item",
                table: "items",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "name_it",
                schema: "item",
                table: "items",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "description_en",
                schema: "item",
                table: "items");

            migrationBuilder.DropColumn(
                name: "description_fr",
                schema: "item",
                table: "items");

            migrationBuilder.DropColumn(
                name: "description_it",
                schema: "item",
                table: "items");

            migrationBuilder.DropColumn(
                name: "name_en",
                schema: "item",
                table: "items");

            migrationBuilder.DropColumn(
                name: "name_fr",
                schema: "item",
                table: "items");

            migrationBuilder.DropColumn(
                name: "name_it",
                schema: "item",
                table: "items");
        }
    }
}
