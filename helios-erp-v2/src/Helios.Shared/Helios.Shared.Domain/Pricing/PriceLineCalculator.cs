namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// Rechnung einer einzelnen Zeile: Faktor, wirksamer Rabatt, Netto, Rabattbeträge und Total, in
/// Hauswährung und in Fremdwährung. Reine Funktionen; die Eingaben werden nicht geprüft
/// (negative Mengen und Preise sind zulässig, Testfall T-10).
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.2 und 4.3, RK-2 bis RK-7
/// (Register B-001, B-003, B-008).
/// </summary>
public static class PriceLineCalculator
{
    private const decimal Hundred = 100m;

    /// <summary>
    /// Faktor <c>f</c> der Zeile. Formel: <c>f = h</c>, wenn die Art Dienstleistung, Miete oder
    /// Lagermiete ist und die Zeile nicht «Pauschalpreis» trägt; sonst <c>f = 1</c>.
    /// Fundstelle: Vertrag 4.3, RK-2; Testfälle T-05 bis T-07.
    /// </summary>
    /// <param name="line">Die Position.</param>
    /// <returns>Der Faktor, mit dem Menge und Preis vervielfacht werden.</returns>
    public static decimal Factor(PriceLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return PriceLineKinds.UsesFactor(line.Kind) && !line.IsFlatPrice ? line.Factor : 1m;
    }

    /// <summary>
    /// Wirksamer Rabatt <c>r*</c> der Zeile in Prozent. Regel: nicht rabattberechtigt → 0;
    /// berechtigt und <c>P1 ≠ 0</c> → <c>P1</c>, auch bei Gebühren (mit
    /// <see cref="PricingOptions.HeaderDiscountAppliesToFees"/> = <c>false</c>: Gebühren → 0);
    /// berechtigt, <c>P1 = 0</c>, Gebühr → 0; berechtigt, <c>P1 = 0</c>, übrige Arten → <c>r</c>.
    /// Fundstelle: Vertrag 4.3, RK-4 (Register C-039); Testfälle T-11 bis T-14.
    /// </summary>
    /// <param name="header">Der Belegkopf mit dem Gesamtrabatt <c>P1</c>.</param>
    /// <param name="line">Die Position mit ihrem Rabatt <c>r</c>.</param>
    /// <param name="options">Die Schalter des Rechenkerns.</param>
    /// <returns>Der Rabatt, mit dem die Zeile gerechnet und gespeichert wird.</returns>
    public static decimal EffectiveDiscountPercent(PriceHeader header, PriceLine line, PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(options);

        if (!line.IsDiscountAllowed)
        {
            return 0m;
        }

        var isFee = line.Kind == PriceLineKind.Fee;
        if (header.DiscountPercent != 0m)
        {
            return isFee && !options.HeaderDiscountAppliesToFees ? 0m : header.DiscountPercent;
        }

        return isFee ? 0m : line.DiscountPercent;
    }

    /// <summary>
    /// Rechnet eine Zeile. Formeln: <c>N = R2(q × f × p)</c>, <c>NF = R2(q × f × pf)</c> (RK-3);
    /// <c>D1 = R2(N × r* / 100)</c>; für k = 2, 3, 4:
    /// <c>Dk = R2((N − D1 − … − D(k−1)) × Pk / 100)</c>, wenn <c>Pk &gt; 0</c>, sonst 0 – die Stufen
    /// 2 bis 4 gelten für jede Zeile, auch für nicht rabattberechtigte (RK-5);
    /// <c>T = N − D1 − D2 − D3 − D4</c> (RK-6). Die Fremdwährung wird gleich aus <c>NF</c> gerechnet.
    /// Die Zeile wird nie auf 5 Rappen gerundet; der Pauschal-Modus des Kopfs ändert sie nicht.
    /// Fundstelle: Vertrag 4.3, RK-3 bis RK-6; Testfälle T-05 bis T-16.
    /// </summary>
    /// <param name="header">Der Belegkopf.</param>
    /// <param name="line">Die Position.</param>
    /// <param name="options">Die Schalter des Rechenkerns.</param>
    /// <returns>Wirksamer Rabatt und Beträge der Zeile in beiden Währungen.</returns>
    public static PriceLineResult Calculate(PriceHeader header, PriceLine line, PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(options);

        var discountPercent = EffectiveDiscountPercent(header, line, options);
        var quantity = line.Quantity * Factor(line);

        var home = Amounts(MoneyRounding.Round2(quantity * line.UnitPrice), discountPercent, header);
        var foreign = Amounts(MoneyRounding.Round2(quantity * line.UnitPriceForeign), discountPercent, header);

        return new PriceLineResult(line.Key, discountPercent, home, foreign);
    }

    /// <summary>
    /// Rabatt, den die Zeile trägt, nachdem der Gesamtrabatt von ≠ 0 auf 0 gesetzt wurde. Regel:
    /// rabattberechtigt → 0, sonst unverändert. Der Befehl des Moduls wendet dies auf alle Zeilen an
    /// und rechnet danach neu.
    /// Fundstelle: Vertrag 4.3, RK-7; Testfall T-17.
    /// </summary>
    /// <param name="line">Die Position.</param>
    /// <returns>Der neue Rabatt der Zeile in Prozent.</returns>
    public static decimal DiscountPercentAfterHeaderDiscountCleared(PriceLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.IsDiscountAllowed ? 0m : line.DiscountPercent;
    }

    private static PriceAmounts Amounts(decimal net, decimal discountPercent, PriceHeader header)
    {
        var discount1 = MoneyRounding.Round2(net * discountPercent / Hundred);
        var discount2 = StageDiscount(net - discount1, header.Discount2Percent);
        var discount3 = StageDiscount(net - discount1 - discount2, header.Discount3Percent);
        var discount4 = StageDiscount(net - discount1 - discount2 - discount3, header.Discount4Percent);

        return new PriceAmounts(
            net,
            discount1,
            discount2,
            discount3,
            discount4,
            net - discount1 - discount2 - discount3 - discount4);
    }

    private static decimal StageDiscount(decimal remaining, decimal stagePercent) =>
        stagePercent > 0m ? MoneyRounding.Round2(remaining * stagePercent / Hundred) : 0m;
}
