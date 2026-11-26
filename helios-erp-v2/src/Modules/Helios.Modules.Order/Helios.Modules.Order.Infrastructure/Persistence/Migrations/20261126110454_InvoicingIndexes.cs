using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InvoicingIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rechnung (Welle 7, R7): Positionen, die an einem Rechnungsentwurf hängen (Status 35), ohne die
            // ganze Tabelle der Positionen zu lesen.
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS ix_order_positions_draft_invoice_id " +
                "ON orders.order_positions (invoice_id) WHERE status = 35 AND is_deleted = false;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS orders.ix_order_positions_draft_invoice_id;");
        }
    }
}
