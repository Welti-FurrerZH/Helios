namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// Rundung von Geldbeträgen im gemeinsamen Rechenkern von Offerte, Auftrag und Rechnung.
/// Beide Rundungen sind kaufmännisch (<see cref="MidpointRounding.AwayFromZero"/>): die Mitte wird
/// vom Nullpunkt weg gerundet, auch bei negativen Beträgen.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.1 und 4.3, RK-1
/// (Register B-007: das Original rundete im Client zur geraden Ziffer).
/// </summary>
public static class MoneyRounding
{
    /// <summary>Anzahl der 5-Rappen-Schritte in einer Währungseinheit.</summary>
    private const decimal FiveCentimeStepsPerUnit = 20m;

    /// <summary>
    /// <c>R2</c>: rundet kaufmännisch auf zwei Stellen. Formel: <c>Round(value, 2)</c>, Mitte vom
    /// Nullpunkt weg (10.005 wird 10.01, −10.005 wird −10.01). Gilt je Zeile.
    /// Fundstelle: Vertrag 4.1 und 4.3, RK-1; Testfall T-01.
    /// </summary>
    /// <param name="value">Der ungerundete Betrag.</param>
    /// <returns>Der Betrag mit höchstens zwei Stellen.</returns>
    public static decimal Round2(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// <c>R5</c>: rundet kaufmännisch auf 5 Rappen. Formel: <c>Round(value × 20, 0) / 20</c>, Mitte
    /// vom Nullpunkt weg (10.025 wird 10.05, −10.025 wird −10.05). Gilt nur für Summen und nur,
    /// wenn die Hauswährung CHF ist; ob gerundet wird, entscheidet der Aufrufer.
    /// Fundstelle: Vertrag 4.1 und 4.3, RK-1; Testfälle T-02 und T-03.
    /// </summary>
    /// <param name="value">Der ungerundete Betrag.</param>
    /// <returns>Der Betrag als Vielfaches von 0.05.</returns>
    public static decimal RoundToFiveCentimes(decimal value) =>
        decimal.Round(value * FiveCentimeStepsPerUnit, 0, MidpointRounding.AwayFromZero) / FiveCentimeStepsPerUnit;
}
