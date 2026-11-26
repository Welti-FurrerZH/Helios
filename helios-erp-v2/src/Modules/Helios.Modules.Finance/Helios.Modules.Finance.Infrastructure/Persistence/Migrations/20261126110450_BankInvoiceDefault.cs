using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BankInvoiceDefault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_invoice_default",
                schema: "finance",
                table: "banks",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_invoice_default",
                schema: "finance",
                table: "banks");
        }
    }
}
