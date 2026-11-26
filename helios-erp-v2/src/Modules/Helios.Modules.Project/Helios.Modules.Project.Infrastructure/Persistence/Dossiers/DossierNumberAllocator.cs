using Helios.Modules.Project.Domain.Dossiers;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.Dossiers;

/// <summary>
/// Vergibt die Laufnummern der Dossiers aus der Zählertabelle <c>project.dossier_number_counters</c>
/// (Muster: <c>AgencyResourceNumberAllocator</c> im Modul Mitarbeiter; Vertrag 5, V-06).
/// </summary>
/// <remarks>
/// <para>
/// Eine einzige Anweisung liest und erhöht den Zähler des Mandanten für den Nummernkreis.
/// PostgreSQL sperrt dabei die Zeile: Zwei gleichzeitige Aufrufe laufen nacheinander und erhalten
/// verschiedene Laufnummern. Gibt es die Zeile noch nicht, legt die Anweisung sie an; treffen dabei
/// zwei Aufrufe zusammen, wartet der zweite auf den ersten und erhöht dann dessen Zeile
/// (<c>ON CONFLICT … DO UPDATE</c>).
/// </para>
/// <para>
/// Die neue Laufnummer ist das Grössere aus «Zähler + 1» und «höchste vorhandene Laufnummer des
/// Kreises + 1», über alle Dossiers des Mandanten, auch gelöschte, übernommene und mehrdeutige.
/// Der Zähler braucht deshalb keinen Startwert und holt Nummern ein, die die Datenübernahme später
/// mitbringt. Nie <c>MAX + 1</c> allein (Entwurf F-01).
/// </para>
/// <para>
/// Die Anweisung läuft ausserhalb der Speicherung des Befehls und gilt sofort. Scheitert das
/// Speichern danach, bleibt die Nummer unbenutzt. Ist der Kreis voll, liefert sie eine Zahl über
/// 999; <see cref="DossierNumber.Compose"/> lehnt sie ab.
/// </para>
/// </remarks>
internal sealed class DossierNumberAllocator(ProjectDbContext context) : IDossierNumberAllocator
{
    // {0} = Mandant, {1} = Nummernkreis, {2} = kleinste Nummer des Kreises (…000), {3} = grösste (…999).
    // Tabellen- und Spaltennamen stehen fest (snake_case, Schema des Moduls); sie stammen nicht aus
    // einer Eingabe.
    private const string Sql =
        "INSERT INTO " + ProjectDbContext.SchemaName + "." + DossierNumberCounterConfiguration.TableName + " AS c (tenant_id, prefix, last_serial) "
        + "SELECT {0}, {1}, CAST(COALESCE((SELECT MAX(d.number) - {2} FROM " + ProjectDbContext.SchemaName + "." + DossierConfiguration.TableName
        + " d WHERE d.tenant_id = {0} AND d.number BETWEEN {2} AND {3}), 0) + 1 AS integer) "
        + "ON CONFLICT (tenant_id, prefix) DO UPDATE SET last_serial = GREATEST(c.last_serial + 1, EXCLUDED.last_serial) "
        + "RETURNING c.last_serial AS \"Value\"";

    public async Task<int> NextSerialAsync(long prefix, CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Dossiernummer vergeben werden.");
        }

        // Prüft auch den Nummernkreis selbst.
        var (from, to) = DossierNumber.Range(prefix);

        // Nicht weiter zusammensetzen (kein Where, kein First): Die Anweisung ist kein SELECT und
        // muss so, wie sie ist, an die Datenbank gehen.
        var serials = await context.Database
            .SqlQueryRaw<int>(Sql, tenantId, prefix, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return serials.Count == 1
            ? serials[0]
            : throw new InvalidOperationException("Der Zähler der Dossiernummern hat keine Laufnummer geliefert.");
    }
}
