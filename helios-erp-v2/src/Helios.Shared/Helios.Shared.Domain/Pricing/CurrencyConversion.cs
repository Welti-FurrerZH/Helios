namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// Umrechnung zwischen Hauswährung und Fremdwährung. Der Kurs ist der volle Kurs: der Wert einer
/// Einheit der Fremdwährung in Hauswährung. Umgerechnet werden Preise (<c>pf = R2(p / k)</c>,
/// <c>p = R2(pf × k)</c>); die Fremdwährungsbeträge einer Zeile entstehen aus dem Preis in
/// Fremdwährung, nicht aus dem Betrag geteilt durch den Kurs.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.3, RK-11 (Register A-047).
/// </summary>
public static class CurrencyConversion
{
    /// <summary>
    /// Wirksamer Kurs <c>k</c>. Formel: <c>rate &gt; 0 ? rate : 1</c>. Ein Kurs von 0 oder darunter
    /// gilt als 1; ohne Fremdwährung ist der Kurs 1.
    /// Fundstelle: Vertrag 4.3, RK-11.
    /// </summary>
    /// <param name="rate">Der gespeicherte Kurs.</param>
    /// <returns>Der Kurs, mit dem gerechnet wird; immer grösser als 0.</returns>
    public static decimal EffectiveRate(decimal rate) => rate > 0m ? rate : 1m;

    /// <summary>
    /// Hauswährung in Fremdwährung. Formel: <c>R2(homeAmount / EffectiveRate(rate))</c>.
    /// Fundstelle: Vertrag 4.3, RK-11; Testfall T-04.
    /// </summary>
    /// <param name="homeAmount">Betrag oder Preis in Hauswährung.</param>
    /// <param name="rate">Voller Kurs; 0 oder kleiner gilt als 1.</param>
    /// <returns>Der Wert in Fremdwährung, kaufmännisch auf zwei Stellen gerundet.</returns>
    public static decimal ToForeign(decimal homeAmount, decimal rate) =>
        MoneyRounding.Round2(homeAmount / EffectiveRate(rate));

    /// <summary>
    /// Fremdwährung in Hauswährung. Formel: <c>R2(foreignAmount × EffectiveRate(rate))</c>.
    /// Fundstelle: Vertrag 4.3, RK-11; Testfall T-04.
    /// </summary>
    /// <param name="foreignAmount">Betrag oder Preis in Fremdwährung.</param>
    /// <param name="rate">Voller Kurs; 0 oder kleiner gilt als 1.</param>
    /// <returns>Der Wert in Hauswährung, kaufmännisch auf zwei Stellen gerundet.</returns>
    public static decimal ToHome(decimal foreignAmount, decimal rate) =>
        MoneyRounding.Round2(foreignAmount * EffectiveRate(rate));
}
