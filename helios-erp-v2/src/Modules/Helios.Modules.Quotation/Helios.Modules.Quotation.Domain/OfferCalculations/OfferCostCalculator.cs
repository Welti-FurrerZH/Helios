using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>
/// Eingabe einer Zeile der Kalkulation eines Verkehrsträgers, so wie sie gespeichert ist.
/// </summary>
/// <param name="Kind">Kostenzeile, «Profit» oder «Total». Gerechnet werden nur Kostenzeilen.</param>
/// <param name="IsIncluded">«inkludiert»: Die Zeile zählt zum Total; sonst ist sie ein Zusatz.</param>
/// <param name="CostSource">Woher der Betrag kommt: von Hand oder aus den Positionen der Offerte.</param>
/// <param name="Quantity">Menge <c>Q</c>.</param>
/// <param name="PriceForeign">Preis in Fremdwährung <c>PF</c>.</param>
/// <param name="AmountForeign">Betrag in Fremdwährung <c>AF</c>, wie er gespeichert oder eingegeben ist.</param>
/// <param name="ExchangeRate">Voller Kurs <c>K</c>; 0 oder kleiner gilt als 1.</param>
/// <param name="Price">Preis in Hauswährung <c>P</c>, wie er gespeichert oder eingegeben ist.</param>
/// <param name="Amount">Betrag in Hauswährung <c>A</c>, wie er gespeichert oder eingegeben ist.</param>
/// <param name="MarginPercent">
/// Von Hand gesetzte Marge in Prozent <c>M%</c>; 0, wenn keine gesetzt ist. Eine aus «Preis VK»
/// errechnete Marge gehört nicht hierher, sonst änderte die nächste Rechnung den Verkaufsbetrag.
/// </param>
/// <param name="SalesPrice">Preis VK <c>PS</c>.</param>
/// <param name="VatRatePercent">Satz <c>t</c> des MwSt.-Codes der Zeile am Offertdatum; leer ohne Code oder Satz.</param>
/// <param name="AmountFromPositions">
/// Summe der Zeilentotale der Positionen, die die Zeile füllen (<see cref="CalculationCostSource"/>
/// ≠ von Hand); leer, wenn die Summe nicht bekannt ist.
/// </param>
public sealed record CostLineInput(
    CalculationLineKind Kind,
    bool IsIncluded,
    CalculationCostSource CostSource,
    decimal Quantity,
    decimal PriceForeign,
    decimal AmountForeign,
    decimal ExchangeRate,
    decimal Price,
    decimal Amount,
    decimal MarginPercent,
    decimal SalesPrice,
    decimal? VatRatePercent,
    decimal? AmountFromPositions);

/// <summary>Gerechnete Werte einer Kostenzeile.</summary>
/// <param name="AmountForeign">Betrag in Fremdwährung <c>AF</c>.</param>
/// <param name="Price">Preis in Hauswährung <c>P</c> (vier Stellen).</param>
/// <param name="Amount">Betrag (Kosten) in Hauswährung <c>A</c>.</param>
/// <param name="MarginPercent">Marge in Prozent <c>M%</c> (zwei Stellen).</param>
/// <param name="MarginAmount">Marge <c>M</c>; immer <c>SalesAmount − Amount</c>.</param>
/// <param name="SalesAmount">Gesamt (Verkauf) <c>AS</c>, ohne MwSt.</param>
/// <param name="VatAmount">MwSt. <c>V</c> auf <c>AS</c>, als eigene Summe.</param>
public sealed record CostLineResult(
    decimal AmountForeign,
    decimal Price,
    decimal Amount,
    decimal MarginPercent,
    decimal MarginAmount,
    decimal SalesAmount,
    decimal VatAmount)
{
    /// <summary>Alle Werte 0 (Zeilen «Profit» und «Total» vor der Summenrechnung).</summary>
    public static CostLineResult Zero { get; } = new(0m, 0m, 0m, 0m, 0m, 0m, 0m);
}

/// <summary>Von Hand gesetzte Gesamtmarge am Total (Altsystem: Zellen der Zeile «Total»).</summary>
public enum MarginOverrideKind
{
    /// <summary>Keine: die Gesamtmarge ist die Summe der Zeilenmargen.</summary>
    None = 0,

    /// <summary>«Marge %» des Totals: <c>M = R2(ΣA × % / 100)</c>.</summary>
    Percent = 1,

    /// <summary>«Marge CHF» des Totals: <c>M</c> wie eingegeben.</summary>
    Amount = 2,

    /// <summary>«Gesamt CHF» des Totals: <c>M = Gesamt − ΣA</c>.</summary>
    SalesAmount = 3,
}

/// <summary>Summen der Kalkulation eines Verkehrsträgers; sie füllen die Zeile «Total» und den Verkehrsträger.</summary>
/// <param name="AmountForeign">Σ Betrag FW der inkludierten Kostenzeilen; leer, wenn sie verschiedene Währungen tragen.</param>
/// <param name="Amount">Σ Kosten <c>ΣA</c> der inkludierten Kostenzeilen.</param>
/// <param name="MarginPercent">Gesamtmarge in Prozent (zwei Stellen).</param>
/// <param name="MarginAmount">Gesamtmarge <c>M</c>.</param>
/// <param name="SalesAmount">Verkauf <c>ΣA + M</c>, ohne MwSt.</param>
/// <param name="VatAmount">Σ MwSt. der inkludierten Kostenzeilen.</param>
/// <param name="ExtrasSalesAmount">Σ Gesamt der nicht inkludierten Kostenzeilen (Zusätze).</param>
public sealed record CostTotals(
    decimal? AmountForeign,
    decimal Amount,
    decimal MarginPercent,
    decimal MarginAmount,
    decimal SalesAmount,
    decimal VatAmount,
    decimal ExtrasSalesAmount);

/// <summary>
/// Rechnung der Kalkulation je Verkehrsträger (Offerte-Entwurf 4.7). Reine Funktionen ohne
/// Datenzugriff; Rundung und Kurs aus dem gemeinsamen Rechenkern (<see cref="MoneyRounding"/>,
/// <see cref="CurrencyConversion"/>; Vertrag 4.4).
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>xsCalculationManager.ReCalcRow</c> (Zeile, <c>CM:596-790</c>), <c>ReCalcTotals</c>
/// (Total, <c>CM:799-904</c>), Handwerte am Total (<c>CM:949-1250</c>) und Summe des
/// Verkehrsträgers (<c>CM:1252-1313</c>).
/// </para>
/// <para>
/// Berichtigt gegenüber dem Altsystem (Register B-004 bis B-006; Entwurf 4.9, F-10 bis F-15):
/// Die MwSt. wird nie in den Verkaufsbetrag eingerechnet, sondern als eigene Summe geführt, und
/// sie stammt aus dem Satz des Codes der Zeile (F-10, F-11). Jede Zeile führt <c>M = AS − A</c>,
/// damit <c>ΣA + ΣM = Σ AS</c> gilt; das Total ist <c>ΣA + M</c> (F-12). Der Verkehrsträger zählt
/// nur inkludierte Kostenzeilen, Zusätze getrennt, «Profit» nie doppelt (F-13). Gerechnet wird mit
/// dem vollen Kurs (F-14); Fremdwährungsbeträge verschiedener Währungen werden nicht addiert
/// (F-15). Kosten 0 ergeben eine Marge von 0 %, keine Division durch 0.
/// </para>
/// <para>
/// Wiederholbar: Wer die gespeicherten Ergebnisse wieder als Eingabe gibt, erhält dieselben Werte.
/// Dafür darf <see cref="CostLineInput.MarginPercent"/> nur eine von Hand gesetzte Marge tragen.
/// </para>
/// </remarks>
public static class OfferCostCalculator
{
    /// <summary>Nachkommastellen der Preise (Spalten <c>decimal(18,4)</c>).</summary>
    public const int PriceDecimals = 4;

    /// <summary>
    /// Rechnet eine Kostenzeile in drei Schritten (Entwurf 4.7). Zeilen «Profit» und «Total» ergeben
    /// <see cref="CostLineResult.Zero"/>; ihre Werte stammen aus <see cref="CalculateTotals"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Schritt 1, Kosten (<c>K</c> = wirksamer Kurs, 0 gilt als 1; <c>CM:645-675</c>):
    /// <c>Q≠0, PF≠0</c>: <c>AF = R2(Q×PF)</c>, <c>P = PF×K</c>, <c>A = R2(Q×P)</c> ·
    /// sonst <c>Q≠0, P≠0</c>: <c>A = R2(Q×P)</c> ·
    /// sonst <c>Q=0, PF≠0</c>: <c>P = PF×K</c>, <c>AF = R2(PF)</c>, <c>A = R2(P)</c> ·
    /// sonst <c>Q=0, PF=0, P≠0</c>: <c>A = R2(P)</c> ·
    /// sonst <c>AF≠0</c>: <c>A = R2(AF×K)</c> · sonst <c>A</c> wie eingegeben.
    /// <c>P</c> wird auf die vier Stellen der Spalte gerundet und <c>A</c> aus diesem Preis gebildet,
    /// damit Menge × gespeicherter Preis den Betrag ergibt.
    /// </para>
    /// <para>
    /// Schritt 1a: Kommt der Betrag aus den Positionen und ist ihre Summe bekannt, gilt
    /// <c>A = R2(Σ T)</c>.
    /// </para>
    /// <para>
    /// Schritt 2, Verkauf (<c>CM:684-700</c>, <c>:706-719</c>): <c>M% ≠ 0</c>: <c>M = R2(A×M%/100)</c>,
    /// <c>AS = A + M</c> · sonst <c>PS ≠ 0</c>: <c>AS = R2(PS×Q)</c>, wobei die Menge 0 wie in
    /// Schritt 1 als 1 gilt; <c>M = AS − A</c>, <c>M% = R2(M×100/A)</c> (bei <c>A = 0</c>: 0) ·
    /// sonst <c>AS = A</c>, <c>M = 0</c>.
    /// </para>
    /// <para>
    /// Schritt 3, MwSt.: <c>V = R2(AS × t / 100)</c>; <c>AS</c> bleibt ohne MwSt. (F-10). Ohne Satz ist
    /// <c>V = 0</c>.
    /// </para>
    /// </remarks>
    /// <param name="input">Die gespeicherten bzw. eingegebenen Werte der Zeile.</param>
    /// <returns>Die gerechneten Werte.</returns>
    public static CostLineResult CalculateLine(CostLineInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Kind != CalculationLineKind.Cost)
        {
            return CostLineResult.Zero;
        }

        var rate = CurrencyConversion.EffectiveRate(input.ExchangeRate);
        var quantity = input.Quantity;
        var priceForeign = input.PriceForeign;
        var amountForeign = input.AmountForeign;
        var price = input.Price;
        decimal amount;

        // Schritt 1: Kosten.
        if (quantity != 0m && priceForeign != 0m)
        {
            amountForeign = MoneyRounding.Round2(quantity * priceForeign);
            price = RoundPrice(priceForeign * rate);
            amount = MoneyRounding.Round2(quantity * price);
        }
        else if (quantity != 0m && price != 0m)
        {
            amount = MoneyRounding.Round2(quantity * price);
        }
        else if (quantity == 0m && priceForeign != 0m)
        {
            // Menge 0 gilt als eine Einheit; der Betrag FW folgt dem Betrag (Altsystem: bleibt stehen).
            price = RoundPrice(priceForeign * rate);
            amountForeign = MoneyRounding.Round2(priceForeign);
            amount = MoneyRounding.Round2(price);
        }
        else if (quantity == 0m && price != 0m)
        {
            amount = MoneyRounding.Round2(price);
        }
        else if (amountForeign != 0m)
        {
            amount = CurrencyConversion.ToHome(amountForeign, rate);
        }
        else
        {
            amount = MoneyRounding.Round2(input.Amount);
        }

        // Schritt 1a: Kosten aus den Positionen der zugeordneten Etappen.
        if (input.CostSource != CalculationCostSource.Manual && input.AmountFromPositions is { } fromPositions)
        {
            amount = MoneyRounding.Round2(fromPositions);
        }

        // Schritt 2: Verkauf. Die Marge ist immer Verkauf − Kosten.
        decimal marginPercent;
        decimal marginAmount;
        decimal salesAmount;
        if (input.MarginPercent != 0m)
        {
            marginPercent = input.MarginPercent;
            marginAmount = MoneyRounding.Round2(amount * marginPercent / 100m);
            salesAmount = amount + marginAmount;
        }
        else if (input.SalesPrice != 0m)
        {
            var salesQuantity = quantity != 0m ? quantity : 1m;
            salesAmount = MoneyRounding.Round2(input.SalesPrice * salesQuantity);
            marginAmount = salesAmount - amount;
            marginPercent = PercentOf(marginAmount, amount);
        }
        else
        {
            salesAmount = amount;
            marginAmount = 0m;
            marginPercent = 0m;
        }

        // Schritt 3: MwSt. als eigene Summe; der Verkaufsbetrag bleibt ohne MwSt.
        var vatAmount = input.VatRatePercent is { } vatRate
            ? MoneyRounding.Round2(salesAmount * vatRate / 100m)
            : 0m;

        return new CostLineResult(amountForeign, price, amount, marginPercent, marginAmount, salesAmount, vatAmount);
    }

    /// <summary>
    /// Bildet die Summen der Kalkulation eines Verkehrsträgers über die gerechneten Zeilen
    /// (Entwurf 4.7, «Total und Verkehrsträger»). Zeilen «Profit» und «Total» zählen nie.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Über die inkludierten Kostenzeilen: <c>ΣA</c>, <c>ΣM</c>, <c>ΣV</c>; <c>ΣAF</c> nur, wenn alle
    /// dieselbe Währung tragen (ohne Währung zählt als eine Währung). Gesamtmarge <c>M</c>: ohne
    /// Handwert <c>ΣM</c> · «Marge %» <c>R2(ΣA × % / 100)</c> · «Marge CHF» der Wert · «Gesamt CHF»
    /// <c>Gesamt − ΣA</c>. Marge in Prozent: beim Handwert «Marge %» dieser, sonst
    /// <c>R2(M × 100 / ΣA)</c>, bei <c>ΣA = 0</c> 0. Verkauf <c>ΣA + M</c>; Zusätze = Σ Gesamt der
    /// nicht inkludierten Kostenzeilen.
    /// </para>
    /// </remarks>
    /// <param name="lines">Eingabe, Ergebnis und Währung jeder Zeile.</param>
    /// <param name="kind">Art des Handwerts am Total.</param>
    /// <param name="overrideValue">Handwert; ohne Wirkung bei <see cref="MarginOverrideKind.None"/>.</param>
    /// <returns>Die Summen.</returns>
    public static CostTotals CalculateTotals(
        IReadOnlyList<(CostLineInput Input, CostLineResult Result, Guid? CurrencyId)> lines,
        MarginOverrideKind kind,
        decimal overrideValue)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var costLines = lines.Where(line => line.Input.Kind == CalculationLineKind.Cost).ToList();
        var included = costLines.Where(line => line.Input.IsIncluded).ToList();

        var amount = included.Sum(line => line.Result.Amount);
        var lineMargins = included.Sum(line => line.Result.MarginAmount);
        var vatAmount = included.Sum(line => line.Result.VatAmount);
        var extras = costLines.Where(line => !line.Input.IsIncluded).Sum(line => line.Result.SalesAmount);

        decimal? amountForeign = included.Select(line => line.CurrencyId).Distinct().Count() <= 1
            ? included.Sum(line => line.Result.AmountForeign)
            : null;

        var marginAmount = kind switch
        {
            MarginOverrideKind.Percent => MoneyRounding.Round2(amount * overrideValue / 100m),
            MarginOverrideKind.Amount => MoneyRounding.Round2(overrideValue),
            MarginOverrideKind.SalesAmount => MoneyRounding.Round2(overrideValue) - amount,
            _ => lineMargins,
        };

        var marginPercent = kind == MarginOverrideKind.Percent
            ? overrideValue
            : PercentOf(marginAmount, amount);

        return new CostTotals(
            amountForeign,
            amount,
            marginPercent,
            marginAmount,
            amount + marginAmount,
            vatAmount,
            extras);
    }

    /// <summary>
    /// Freigabe (Entwurf 4.7): «genehmigt» darf setzen oder aufheben, wessen Freigabegrenze
    /// mindestens Verkauf plus Zusätze des Verkehrsträgers beträgt. Ohne Grenze darf niemand
    /// freigeben (Altsystem: <c>CM:157-174</c>, dort nur gegen den Verkauf, F-13).
    /// </summary>
    /// <param name="limit">Freigabegrenze des Benutzers im Bereich der Offerte; leer = keine.</param>
    /// <param name="salesAmount">Verkauf des Verkehrsträgers.</param>
    /// <param name="extrasSalesAmount">Zusätze des Verkehrsträgers.</param>
    public static bool MayApprove(decimal? limit, decimal salesAmount, decimal extrasSalesAmount) =>
        limit is { } value && salesAmount + extrasSalesAmount <= value;

    private static decimal RoundPrice(decimal value) =>
        decimal.Round(value, PriceDecimals, MidpointRounding.AwayFromZero);

    private static decimal PercentOf(decimal part, decimal whole) =>
        whole == 0m ? 0m : MoneyRounding.Round2(part * 100m / whole);
}
