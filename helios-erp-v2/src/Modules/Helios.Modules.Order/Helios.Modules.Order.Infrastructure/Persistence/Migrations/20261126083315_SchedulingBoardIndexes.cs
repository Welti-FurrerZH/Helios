using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SchedulingBoardIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Indizes der Dispositionstafel (Welle 5); von Hand, weil EF weder Ausdrucks- noch
            // Teilindizes dieser Form aus dem Modell ableitet. Tafel und Planung lesen die Etappen
            // eines Bereichs, die einen Tag schneiden; die Liste ohne Zeit die offenen ohne Zeit;
            // die Belegung die Zuteilungen eines Zeitraums.
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS ix_order_tasks_scheduling_department_id_date_end " +
                "ON orders.order_tasks (scheduling_department_id, (COALESCE(date_to, date_from)));");
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS ix_order_tasks_untimed " +
                "ON orders.order_tasks (scheduling_department_id, date_from) " +
                "WHERE show_in_scheduling AND status < 25 AND depot_time_from IS NULL AND customer_time_from IS NULL;");
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS ix_order_task_assignments_tenant_id_date_to " +
                "ON orders.order_task_assignments (tenant_id, date_to);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS orders.ix_order_task_assignments_tenant_id_date_to;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS orders.ix_order_tasks_untimed;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS orders.ix_order_tasks_scheduling_department_id_date_end;");
        }
    }
}
