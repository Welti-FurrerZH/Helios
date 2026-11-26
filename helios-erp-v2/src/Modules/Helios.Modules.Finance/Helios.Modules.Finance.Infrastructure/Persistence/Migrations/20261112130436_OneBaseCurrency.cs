using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OneBaseCurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Von Hand: Das Modell kennt keine Ausschluss-Sperren. Sie prüft erst am Ende der Transaktion,
            // damit der Wechsel der Hauswährung (zwei Zeilen in einem Speichern) von der Reihenfolge unabhängig ist.
            migrationBuilder.Sql(
                """
                ALTER TABLE finance.currencies
                    ADD CONSTRAINT ex_currencies_one_base_currency
                    EXCLUDE USING btree (tenant_id WITH =)
                    WHERE (is_base_currency AND NOT is_deleted)
                    DEFERRABLE INITIALLY DEFERRED;
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE finance.currencies DROP CONSTRAINT ex_currencies_one_base_currency;");

        }
    }
}
