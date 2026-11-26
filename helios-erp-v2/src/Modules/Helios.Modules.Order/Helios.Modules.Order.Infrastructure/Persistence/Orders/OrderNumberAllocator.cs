using System.Globalization;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>
/// Vergibt die Auftragsnummern aus der Zählertabelle <c>orders.order_number_counters</c>, je Mandant
/// und Bereichsnummer (Entwurf Auftrag 3.10; Vertrag 5, V-06; Muster
/// <c>AgencyResourceNumberAllocator</c>).
/// </summary>
/// <remarks>
/// <para>
/// Eine einzige Anweisung liest und erhöht den Zähler. PostgreSQL sperrt dabei die Zeile: Zwei
/// gleichzeitige Aufrufe laufen nacheinander und erhalten verschiedene Nummern. Gibt es die Zeile
/// noch nicht, legt die Anweisung sie an; treffen dabei zwei Aufrufe zusammen, wartet der zweite auf
/// den ersten und erhöht dann dessen Zeile (<c>ON CONFLICT … DO UPDATE</c>).
/// </para>
/// <para>
/// Die neue Nummer ist das Grössere aus «Zähler + 1» und «höchste Auftragsnummer im Block + 1» (auch
/// gelöschter Aufträge), mindestens die erste Nummer des Blocks (<see cref="OrderNumbering.Block"/>,
/// dieselbe Regel wie <see cref="OrderNumbering.Next"/>). Nie <c>MAX + 1</c> allein: Der Zähler merkt
/// sich auch Nummern, deren Auftrag nie gespeichert wurde. Liegt die neue Nummer nach dem Ende des
/// Blocks, schreibt die Anweisung nichts und liefert keine Zeile; dann wird abgelehnt (F-11).
/// </para>
/// <para>
/// Die Anweisung läuft ausserhalb der Speicherung des Befehls und gilt sofort. Scheitert das
/// Speichern danach, bleibt die Nummer unbenutzt.
/// </para>
/// </remarks>
internal sealed class OrderNumberAllocator(OrderDbContext context) : IOrderNumberAllocator
{
    // {0} = Mandant, {1} = Bereichsnummer, {2} = erste und {3} = letzte Nummer des Blocks.
    // Tabellen- und Spaltennamen stehen fest (snake_case, Schema des Moduls); sie stammen nicht aus
    // einer Eingabe.
    internal const string Sql =
        "INSERT INTO " + OrderDbContext.SchemaName + "." + OrderNumberCounterConfiguration.TableName
        + " AS c (tenant_id, department_number, last_number) "
        + "SELECT {0}, {1}, n.next_number FROM (SELECT GREATEST({2} - 1, COALESCE((SELECT MAX(o.number) FROM "
        + OrderDbContext.SchemaName + "." + OrderEntryConfiguration.TableName
        + " o WHERE o.tenant_id = {0} AND o.number BETWEEN {2} AND {3}), 0)) + 1 AS next_number) n "
        + "WHERE n.next_number <= {3} "
        + "ON CONFLICT (tenant_id, department_number) DO UPDATE "
        + "SET last_number = GREATEST(c.last_number + 1, EXCLUDED.last_number) "
        + "WHERE GREATEST(c.last_number + 1, EXCLUDED.last_number) <= {3} "
        + "RETURNING c.last_number AS \"Value\"";

    public async Task<int> NextAsync(int departmentNumber, CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Auftragsnummer vergeben werden.");
        }

        // Prüft die Bereichsnummer (Regel order.number.department_out_of_range).
        var (first, last) = OrderNumbering.Block(departmentNumber);

        // Nicht weiter zusammensetzen (kein Where, kein First): Die Anweisung ist kein SELECT und
        // muss so, wie sie ist, an die Datenbank gehen.
        var numbers = await context.Database
            .SqlQueryRaw<int>(Sql, tenantId, departmentNumber, first, last)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return numbers.Count switch
        {
            1 => numbers[0],
            0 => throw new BusinessRuleViolationException(
                OrderNumbering.BlockExhaustedRule,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Die Auftragsnummern des Bereichs {0} sind aufgebraucht (Block {1} bis {2}). Bitte die Systemverwaltung benachrichtigen.",
                    departmentNumber,
                    first,
                    last)),
            _ => throw new InvalidOperationException("Die Nummernfolge der Aufträge hat mehr als eine Nummer geliefert."),
        };
    }
}
