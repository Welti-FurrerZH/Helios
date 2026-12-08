using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// «Festpreis je Periode» einer Mietposition auf der Rechnung (Reg. C-091): Die Zeile verrechnet Festpreis ×
/// Periodenzahl, unabhängig von der Lagermenge. Einzelrechnung (<see cref="InvoiceLineProposal"/>) und Serie
/// (<c>SeriesProposalBuilder</c>) bilden die Zeile gleich: je Mietkonto-Position eine Zeile über alle ihre Perioden der
/// Rechnung, auch wenn ein Mengenwechsel die Perioden trennt; so wird der Betrag einmal gerundet.
/// </summary>
/// <remarks>
/// <para>
/// Darstellung: Menge 1 (Pauschale), Stunden/Periode = Summe der Perioden, Preis = Festpreis je Periode in CHF. Der
/// Rechenkern rechnet N = R2(1 × Perioden × Festpreis) und damit genau Festpreis × Periodenzahl: ohne Teilen durch die
/// Menge und ohne zweite Rundung; R2 rundet nur, wo auch die Rechnung von Hand auf Rappen runden muss (etwa
/// 0.5 × 10.05). Rabatt (R-24) und Fremdwährung (R-46: Preis in CHF, Fremdwährungspreis zum Kurs der Rechnung) wirken
/// wie auf jede andere Zeile.
/// </para>
/// <para>
/// Verworfen: Preis = Festpreis × Perioden / Menge (Teilen durch die Menge, Rundungsdifferenz) und Menge = Perioden
/// mit Stunden/Periode 1 (die Gebühren desselben Auftrags übernehmen die Stunden/Periode der Mietzeile, R-25 und
/// Serie Befund serie/B2, und würden dann nur einmal statt je Periode verrechnet).
/// </para>
/// <para>
/// Die Lagermenge bleibt in den Perioden der Zeile sichtbar (<see cref="InvoiceLinePeriodInput.Quantity"/> trägt die
/// tatsächliche Menge) und geht so unverändert in die Nachmeldung an das Mietkonto (R-87). Die Mindestmenge (R-82)
/// gilt für eine Zeile mit Festpreis nicht. Zählt der Faktor für die Zeile nicht (Art ohne Stunden/Periode oder
/// «Pauschalpreis», <see cref="PriceLineCalculator"/>), trägt der Preis Festpreis × Perioden (R2), damit der Betrag
/// derselbe bleibt.
/// </para>
/// </remarks>
internal static class RentFixedPrice
{
    /// <summary>Menge einer Zeile mit Festpreis: eine Pauschale.</summary>
    public const decimal Quantity = 1m;

    /// <summary>Ob der Rechenkern die Stunden/Periode der Zeile zählt (Art mit Faktor und kein «Pauschalpreis»).</summary>
    /// <param name="kind">Art der Zeile.</param>
    /// <param name="isFlatPrice">«Pauschalpreis», wie das Zusammenstellen ihn für die Zeile setzt.</param>
    /// <returns><c>true</c>, wenn N = Menge × Faktor × Preis.</returns>
    public static bool FactorCounts(PriceLineKind kind, bool isFlatPrice) =>
        PriceLineKinds.UsesFactor(kind) && !isFlatPrice;

    /// <summary>Preis der Zeile in CHF: der Festpreis, wenn der Faktor zählt, sonst Festpreis × Perioden (R2).</summary>
    /// <param name="fixedPricePerPeriod">Festpreis je Periode der Mietposition.</param>
    /// <param name="periods">Summe der Perioden der Zeile.</param>
    /// <param name="factorCounts">Ergebnis von <see cref="FactorCounts"/>.</param>
    /// <returns>Der Preis, der mit Menge 1 den Betrag Festpreis × Perioden ergibt.</returns>
    public static decimal UnitPrice(decimal fixedPricePerPeriod, decimal periods, bool factorCounts) =>
        factorCounts ? fixedPricePerPeriod : MoneyRounding.Round2(fixedPricePerPeriod * periods);

    /// <summary>Die Mietkonto-Positionen mit Festpreis unter diesen Perioden.</summary>
    /// <param name="periods">Offene Perioden aus dem Mietkonto.</param>
    /// <returns>Ihre Ids.</returns>
    public static HashSet<Guid> LineIds(IEnumerable<RentPeriodLine> periods) =>
        [.. periods.Where(period => period.FixedPricePerPeriod is not null).Select(period => period.RentAccountLineId)];

    /// <summary>
    /// Ob eine Zeile mit diesen Perioden eine Zeile mit Festpreis ist: Sie hat Perioden, und alle gehören zu
    /// Positionen mit Festpreis. Ihr Preis kommt nicht aus der Preisliste (R-23), und Preis 0 ist gewollt.
    /// </summary>
    /// <param name="rentAccountLineIds">Die Mietkonto-Positionen der Perioden der Zeile.</param>
    /// <param name="fixedLineIds">Ergebnis von <see cref="LineIds"/>.</param>
    /// <returns><c>true</c> für eine Zeile mit Festpreis.</returns>
    public static bool IsFixed(IEnumerable<Guid?>? rentAccountLineIds, IReadOnlySet<Guid> fixedLineIds)
    {
        ArgumentNullException.ThrowIfNull(fixedLineIds);
        if (rentAccountLineIds is null || fixedLineIds.Count == 0)
        {
            return false;
        }

        var any = false;
        foreach (var id in rentAccountLineIds)
        {
            if (id is not { } lineId || !fixedLineIds.Contains(lineId))
            {
                return false;
            }

            any = true;
        }

        return any;
    }
}
