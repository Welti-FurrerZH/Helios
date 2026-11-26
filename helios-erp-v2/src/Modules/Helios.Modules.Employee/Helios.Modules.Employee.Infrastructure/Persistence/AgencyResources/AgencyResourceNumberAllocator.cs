using Helios.Modules.Employee.Domain.AgencyResources;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Employee.Infrastructure.Persistence.AgencyResources;

/// <summary>
/// Vergibt die Nummern der Agenturmitarbeiter und Agenturfahrzeuge aus der Zählertabelle
/// <c>employee.agency_resource_counters</c>.
/// </summary>
/// <remarks>
/// <para>
/// Eine einzige Anweisung liest und erhöht den Zähler des Mandanten. PostgreSQL sperrt dabei die
/// Zeile: Zwei gleichzeitige Aufrufe laufen nacheinander und erhalten verschiedene Nummern. Gibt
/// es die Zeile noch nicht, legt die Anweisung sie an; treffen dabei zwei Aufrufe zusammen, wartet
/// der zweite auf den ersten und erhöht dann dessen Zeile (<c>ON CONFLICT … DO UPDATE</c>).
/// </para>
/// <para>
/// Die neue Nummer ist das Grössere aus «Zähler + 1» und «höchste Nummer beider Tabellen + 1»
/// (auch gelöschter Zeilen), mindestens 8000001. Der Zähler braucht deshalb keinen Startwert aus
/// den vorhandenen Daten, und er holt Nummern ein, die die Datenübernahme später mitbringt.
/// </para>
/// <para>
/// Die Anweisung läuft ausserhalb der Speicherung des Befehls und gilt sofort. Scheitert das
/// Speichern danach, bleibt die Nummer unbenutzt.
/// </para>
/// </remarks>
internal sealed class AgencyResourceNumberAllocator(EmployeeDbContext context) : IAgencyResourceNumberAllocator
{
    // {0} = Mandant, {1} = Wert, über dem die Nummern beginnen. Tabellen- und Spaltennamen stehen
    // fest (snake_case, Schema des Moduls); sie stammen nicht aus einer Eingabe.
    private const string Sql =
        "INSERT INTO " + EmployeeDbContext.SchemaName + "." + AgencyResourceCounterConfiguration.TableName + " AS c (tenant_id, last_number) "
        + "SELECT {0}, GREATEST({1}, "
        + "COALESCE((SELECT MAX(e.employee_number) FROM " + EmployeeDbContext.SchemaName + ".agency_employees e WHERE e.tenant_id = {0}), 0), "
        + "COALESCE((SELECT MAX(v.number) FROM " + EmployeeDbContext.SchemaName + ".agency_vehicles v WHERE v.tenant_id = {0}), 0)) + 1 "
        + "ON CONFLICT (tenant_id) DO UPDATE SET last_number = GREATEST(c.last_number + 1, EXCLUDED.last_number) "
        + "RETURNING c.last_number AS \"Value\"";

    public async Task<int> NextAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Nummer vergeben werden.");
        }

        // Nicht weiter zusammensetzen (kein Where, kein First): Die Anweisung ist kein SELECT und
        // muss so, wie sie ist, an die Datenbank gehen.
        var numbers = await context.Database
            .SqlQueryRaw<int>(Sql, tenantId, AgencyResourceNumbers.Base)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return numbers.Count == 1
            ? numbers[0]
            : throw new InvalidOperationException("Die Nummernfolge der Agentur-Ressourcen hat keine Nummer geliefert.");
    }
}
