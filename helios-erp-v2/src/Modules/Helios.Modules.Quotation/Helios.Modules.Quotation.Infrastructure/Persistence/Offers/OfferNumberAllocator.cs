using Helios.Modules.Quotation.Domain.Offers;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Offers;

/// <summary>
/// Zähler der Offertnummern: je Mandant und Zählername (Abkürzung des Bereichs + Jahr) eine Zeile
/// mit der zuletzt vergebenen laufenden Nummer (Tabelle <c>quotation.offer_number_counters</c>;
/// Altsystem <c>xst_AutoId</c>).
/// </summary>
/// <remarks>
/// Die Zeile wird nie über EF Core geschrieben, nur über die eine Anweisung in
/// <see cref="OfferNumberAllocator"/> und durch die Übernahme der Zählerstände (Paket 6). Die Klasse
/// steht im Modell, damit die Migration die Tabelle anlegt.
/// </remarks>
public sealed class OfferNumberCounter
{
    /// <summary>Mandant, dem der Zähler gehört.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>Zählername, z. B. «ZH2026» (<see cref="OfferNumbers.CounterName"/>).</summary>
    public string CounterName { get; private set; } = string.Empty;

    /// <summary>Die zuletzt vergebene laufende Nummer.</summary>
    public int LastNumber { get; private set; }

    /// <summary>Für die Übernahme der Zählerstände aus <c>xst_AutoId</c> (Paket 6).</summary>
    public static OfferNumberCounter FromLegacy(Guid tenantId, string counterName, int lastNumber) =>
        new() { TenantId = tenantId, CounterName = counterName, LastNumber = lastNumber };
}

/// <summary>
/// Vergibt Offertnummern aus <c>quotation.offer_number_counters</c> nach dem Muster
/// <c>AgencyResourceNumberAllocator</c> (Vertrag 5, V-06).
/// </summary>
/// <remarks>
/// <para>
/// Eine einzige Anweisung liest und erhöht den Zähler. PostgreSQL sperrt dabei die Zeile: Zwei
/// gleichzeitige Aufrufe laufen nacheinander und erhalten verschiedene Nummern. Gibt es die Zeile
/// noch nicht, legt die Anweisung sie an; treffen dabei zwei Aufrufe zusammen, wartet der zweite auf
/// den ersten und erhöht dann dessen Zeile (<c>ON CONFLICT … DO UPDATE</c>).
/// </para>
/// <para>
/// Neuer Stand = Grösstes aus «Zähler + 1», «höchste vergebene laufende Nummer dieses Zählernamens
/// + 1» (über alle Offerten des Mandanten, auch gelöschte, mit genau «Zählername-Ziffern») und 1001.
/// So holt der Zähler Nummern ein, die die Übernahme mitbringt, und braucht keinen Startwert.
/// </para>
/// <para>
/// Die Anweisung läuft ausserhalb der Speicherung des Befehls und gilt sofort. Scheitert das
/// Speichern danach, bleibt die Nummer unbenutzt (Lücke, Entwurf 3.7).
/// </para>
/// </remarks>
internal sealed class OfferNumberAllocator(QuotationDbContext context) : IOfferNumberAllocator
{
    // {0} = Mandant, {1} = Zählername, {2} = erste laufende Nummer, {3} = Anfang der Nummer
    // («Zählername-»), {4} = Länge des Anfangs, {5} = Stelle der ersten Ziffer. Tabellen- und
    // Spaltennamen stehen fest; sie stammen nicht aus einer Eingabe.
    private const string Sql =
        "INSERT INTO " + QuotationDbContext.SchemaName + "." + OfferNumberCounterConfiguration.TableName + " AS c (tenant_id, counter_name, last_number) "
        + "SELECT {0}, {1}, GREATEST({2}, COALESCE((SELECT MAX(CASE WHEN substring(o.number FROM {5}) ~ '^[0-9]{{1,9}}$' "
        + "THEN CAST(substring(o.number FROM {5}) AS integer) END) "
        + "FROM " + QuotationDbContext.SchemaName + ".offers o WHERE o.tenant_id = {0} AND left(o.number, {4}) = {3}), 0) + 1) "
        + "ON CONFLICT (tenant_id, counter_name) DO UPDATE SET last_number = GREATEST(c.last_number + 1, EXCLUDED.last_number) "
        + "RETURNING c.last_number AS \"Value\"";

    public async Task<string> NextAsync(string? abbreviation, int year, CancellationToken ct)
    {
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Offertnummer vergeben werden.");
        }

        var counterName = OfferNumbers.CounterName(abbreviation, year);
        var prefix = counterName + "-";

        // Nicht weiter zusammensetzen (kein Where, kein First): Die Anweisung ist kein SELECT und
        // muss so, wie sie ist, an die Datenbank gehen.
        var numbers = await context.Database
            .SqlQueryRaw<int>(Sql, tenantId, counterName, OfferNumbers.FirstRunningNumber, prefix, prefix.Length, prefix.Length + 1)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return numbers.Count == 1
            ? OfferNumbers.Format(counterName, numbers[0])
            : throw new InvalidOperationException("Der Zähler der Offertnummern hat keine Nummer geliefert.");
    }
}
