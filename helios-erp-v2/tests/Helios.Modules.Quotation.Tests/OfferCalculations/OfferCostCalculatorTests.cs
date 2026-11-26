using FluentAssertions;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;

namespace Helios.Modules.Quotation.Tests.OfferCalculations;

/// <summary>
/// Rechnung der Kalkulation je Verkehrsträger (Offerte-Entwurf 4.7, berichtigte Fehler F-10 bis
/// F-15; Register B-004 bis B-006).
/// </summary>
public sealed class OfferCostCalculatorTests
{
    private static CostLineInput Line(
        decimal quantity = 0m,
        decimal priceForeign = 0m,
        decimal amountForeign = 0m,
        decimal rate = 1m,
        decimal price = 0m,
        decimal amount = 0m,
        decimal marginPercent = 0m,
        decimal salesPrice = 0m,
        decimal? vatRate = null,
        bool isIncluded = true,
        CalculationCostSource costSource = CalculationCostSource.Manual,
        decimal? fromPositions = null,
        CalculationLineKind kind = CalculationLineKind.Cost) =>
        new(kind, isIncluded, costSource, quantity, priceForeign, amountForeign, rate, price, amount,
            marginPercent, salesPrice, vatRate, fromPositions);

    private static (CostLineInput Input, CostLineResult Result, Guid? CurrencyId) Calculated(CostLineInput input, Guid? currencyId = null) =>
        (input, OfferCostCalculator.CalculateLine(input), currencyId);

    /// <summary>Gibt das Ergebnis wieder als Eingabe, wie es nach dem Speichern geschieht.</summary>
    private static CostLineInput Stored(CostLineInput input, CostLineResult result) =>
        input with
        {
            AmountForeign = result.AmountForeign,
            Price = result.Price,
            Amount = result.Amount,
        };

    // ---- Schritt 1: Kosten ---------------------------------------------------

    [Fact]
    public void Menge_und_Preis_FW_ergeben_Betrag_FW_Preis_und_Betrag_mit_vollem_Kurs()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 2m, priceForeign: 100m, rate: 0.934567m));

        result.AmountForeign.Should().Be(200.00m);
        result.Price.Should().Be(93.4567m);
        result.Amount.Should().Be(186.91m);   // gekürzter Kurs 0.93 ergäbe 186.00 (F-14)
    }

    [Fact]
    public void Preis_wird_auf_vier_Stellen_gerundet_und_der_Betrag_daraus_gebildet()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 1000m, priceForeign: 1m, rate: 0.93456789m));

        result.Price.Should().Be(0.9346m);
        result.Amount.Should().Be(934.60m);
    }

    [Fact]
    public void Kurs_null_oder_negativ_gilt_als_eins()
    {
        OfferCostCalculator.CalculateLine(Line(quantity: 3m, priceForeign: 10m, rate: 0m)).Amount.Should().Be(30m);
        OfferCostCalculator.CalculateLine(Line(quantity: 3m, priceForeign: 10m, rate: -2m)).Amount.Should().Be(30m);
    }

    [Fact]
    public void Ohne_Preis_FW_rechnet_Menge_mal_Preis_und_laesst_den_Betrag_FW_stehen()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 3m, price: 12.3456m, amountForeign: 5m));

        result.Amount.Should().Be(37.04m);
        result.Price.Should().Be(12.3456m);
        result.AmountForeign.Should().Be(5m);
    }

    [Fact]
    public void Menge_null_mit_Preis_FW_gilt_als_eine_Einheit()
    {
        var result = OfferCostCalculator.CalculateLine(Line(priceForeign: 50m, rate: 1.1m, amountForeign: 999m));

        result.Price.Should().Be(55.0000m);
        result.Amount.Should().Be(55.00m);
        result.AmountForeign.Should().Be(50.00m);
    }

    [Fact]
    public void Menge_null_mit_Preis_ergibt_den_Preis_kaufmaennisch_gerundet()
    {
        OfferCostCalculator.CalculateLine(Line(price: 80.125m)).Amount.Should().Be(80.13m);
        OfferCostCalculator.CalculateLine(Line(price: -80.125m)).Amount.Should().Be(-80.13m);
    }

    [Fact]
    public void Nur_Betrag_FW_ergibt_den_Betrag_ueber_den_Kurs()
    {
        OfferCostCalculator.CalculateLine(Line(amountForeign: 100m, rate: 0.9345m)).Amount.Should().Be(93.45m);
        OfferCostCalculator.CalculateLine(Line(quantity: 2m, amountForeign: 100m, rate: 0.9345m)).Amount.Should().Be(93.45m);
    }

    [Fact]
    public void Ohne_Menge_Preise_und_Betrag_FW_gilt_der_eingegebene_Betrag()
    {
        OfferCostCalculator.CalculateLine(Line(amount: 250m)).Amount.Should().Be(250m);
    }

    // ---- Schritt 1a: Kosten aus den Positionen --------------------------------

    [Theory]
    [InlineData(CalculationCostSource.ServicePositions)]
    [InlineData(CalculationCostSource.SalesPositions)]
    public void Betrag_aus_den_Positionen_ersetzt_die_eigene_Rechnung(CalculationCostSource source)
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 1m, price: 100m, costSource: source, fromPositions: 598.50m));

        result.Amount.Should().Be(598.50m);
    }

    [Fact]
    public void Unbekannte_Summe_der_Positionen_laesst_die_eigene_Rechnung_gelten()
    {
        var result = OfferCostCalculator.CalculateLine(
            Line(quantity: 1m, price: 100m, costSource: CalculationCostSource.ServicePositions, fromPositions: null));

        result.Amount.Should().Be(100m);
    }

    [Fact]
    public void Summe_der_Positionen_wirkt_nicht_auf_eine_Zeile_von_Hand()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 1m, price: 100m, fromPositions: 598.50m));

        result.Amount.Should().Be(100m);
    }

    // ---- Schritt 2: Verkauf --------------------------------------------------

    [Fact]
    public void Marge_in_Prozent_ergibt_Marge_und_Verkauf()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 2m, priceForeign: 100m, rate: 0.9345m, marginPercent: 15m));

        result.Amount.Should().Be(186.90m);
        result.MarginAmount.Should().Be(28.04m);   // roh 28.035
        result.SalesAmount.Should().Be(214.94m);
        result.MarginPercent.Should().Be(15m);
    }

    [Fact]
    public void Preis_VK_ergibt_Verkauf_und_die_Marge_als_Differenz()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 2m, priceForeign: 100m, rate: 0.9345m, salesPrice: 120m));

        result.SalesAmount.Should().Be(240.00m);
        result.MarginAmount.Should().Be(53.10m);
        result.MarginPercent.Should().Be(28.41m);   // roh 28.4109…
    }

    [Fact]
    public void Preis_VK_mit_Menge_null_gilt_fuer_eine_Einheit_wie_die_Kosten()
    {
        var result = OfferCostCalculator.CalculateLine(Line(price: 80m, salesPrice: 100m));

        result.Amount.Should().Be(80m);
        result.SalesAmount.Should().Be(100m);
        result.MarginAmount.Should().Be(20m);
        result.MarginPercent.Should().Be(25m);
    }

    [Fact]
    public void Preis_VK_ohne_Kosten_ergibt_null_Prozent_ohne_Ausnahme()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 1m, salesPrice: 50m));

        result.Amount.Should().Be(0m);
        result.SalesAmount.Should().Be(50m);
        result.MarginAmount.Should().Be(50m);
        result.MarginPercent.Should().Be(0m);
    }

    [Fact]
    public void Marge_in_Prozent_geht_dem_Preis_VK_vor()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 1m, price: 100m, marginPercent: 10m, salesPrice: 999m));

        result.SalesAmount.Should().Be(110m);
        result.MarginAmount.Should().Be(10m);
    }

    [Fact]
    public void Ohne_Marge_und_Preis_VK_ist_der_Verkauf_gleich_den_Kosten()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 4m, price: 25m));

        result.SalesAmount.Should().Be(100m);
        result.MarginAmount.Should().Be(0m);
        result.MarginPercent.Should().Be(0m);
    }

    [Fact]
    public void Marge_wird_kaufmaennisch_gerundet()
    {
        OfferCostCalculator.CalculateLine(Line(amount: 0.5m, marginPercent: 1m)).MarginAmount.Should().Be(0.01m);
        OfferCostCalculator.CalculateLine(Line(amount: -0.5m, marginPercent: 1m)).MarginAmount.Should().Be(-0.01m);
    }

    [Fact]
    public void Gutschrift_mit_negativem_Preis_rechnet_spiegelbildlich()
    {
        var result = OfferCostCalculator.CalculateLine(Line(quantity: 1m, price: -50m, marginPercent: 10m));

        result.Amount.Should().Be(-50m);
        result.MarginAmount.Should().Be(-5m);
        result.SalesAmount.Should().Be(-55m);
    }

    // ---- Schritt 3: MwSt. (F-10, F-11) ----------------------------------------

    [Fact]
    public void MwSt_ist_eine_eigene_Summe_und_steckt_nicht_im_Verkauf()
    {
        var result = OfferCostCalculator.CalculateLine(
            Line(quantity: 2m, priceForeign: 100m, rate: 0.9345m, marginPercent: 15m, vatRate: 8.1m));

        result.SalesAmount.Should().Be(214.94m);
        result.VatAmount.Should().Be(17.41m);   // roh 17.41014
        result.MarginAmount.Should().Be(result.SalesAmount - result.Amount);
    }

    [Fact]
    public void Ohne_Satz_gibt_es_keine_MwSt()
    {
        OfferCostCalculator.CalculateLine(Line(quantity: 1m, price: 100m)).VatAmount.Should().Be(0m);
    }

    [Fact]
    public void Wiederholte_Rechnung_aendert_weder_Verkauf_noch_MwSt()
    {
        // Fall des Altsystems (F-10): inkludiert, Preis VK, keine Marge in Prozent, MwSt.-Satz ≠ 0.
        var input = Line(quantity: 2m, price: 100m, salesPrice: 120m, vatRate: 8.1m);
        var first = OfferCostCalculator.CalculateLine(input);

        var second = OfferCostCalculator.CalculateLine(Stored(input, first));
        var third = OfferCostCalculator.CalculateLine(Stored(input, second));

        first.SalesAmount.Should().Be(240m);
        first.VatAmount.Should().Be(19.44m);
        second.Should().Be(first);
        third.Should().Be(first);
    }

    [Theory]
    [InlineData("2", "100", "0", "0", "0.9345", "15", "0")]
    [InlineData("3", "0", "12.3456", "0", "1", "0", "20")]
    [InlineData("0", "50", "0", "0", "1.1", "0", "0")]
    [InlineData("0", "0", "0", "100", "0.9345", "7.5", "0")]
    [InlineData("1.5", "33.3333", "0", "0", "1.0717", "0", "55.5")]
    public void Jede_Rechnung_ist_wiederholbar(
        string quantity, string priceForeign, string price, string amountForeign, string rate, string marginPercent, string salesPrice)
    {
        var input = Line(
            D(quantity), D(priceForeign), D(amountForeign), D(rate), D(price), 0m, D(marginPercent), D(salesPrice), vatRate: 8.1m);
        var first = OfferCostCalculator.CalculateLine(input);

        OfferCostCalculator.CalculateLine(Stored(input, first)).Should().Be(first);
        first.MarginAmount.Should().Be(first.SalesAmount - first.Amount);
    }

    [Theory]
    [InlineData(CalculationLineKind.Profit)]
    [InlineData(CalculationLineKind.Total)]
    public void Profit_und_Total_werden_nicht_als_Zeile_gerechnet(CalculationLineKind kind)
    {
        OfferCostCalculator.CalculateLine(Line(quantity: 1m, price: 100m, kind: kind)).Should().Be(CostLineResult.Zero);
    }

    // ---- Total und Verkehrsträger --------------------------------------------

    private static IReadOnlyList<(CostLineInput Input, CostLineResult Result, Guid? CurrencyId)> Sample() =>
    [
        Calculated(Line(quantity: 2m, priceForeign: 100m, rate: 0.9345m, marginPercent: 15m, vatRate: 8.1m)), // A 186.90, AS 214.94
        Calculated(Line(quantity: 2m, price: 100m, salesPrice: 120m, vatRate: 8.1m)),                         // A 200.00, AS 240.00
        Calculated(Line(quantity: 1m, price: 613.10m)),                                                       // A 613.10, AS 613.10
        Calculated(Line(quantity: 1m, price: 80m, salesPrice: 95m, vatRate: 8.1m, isIncluded: false)),        // Zusatz AS 95.00
        Calculated(Line(kind: CalculationLineKind.Profit, amount: 500m)),
        Calculated(Line(kind: CalculationLineKind.Total, amount: 500m)),
    ];

    [Fact]
    public void Total_ist_Kosten_plus_Summe_der_Zeilenmargen_gleich_Summe_der_Verkaeufe()
    {
        var lines = Sample();
        var included = lines.Where(line => line.Input.Kind == CalculationLineKind.Cost && line.Input.IsIncluded).ToList();

        var totals = OfferCostCalculator.CalculateTotals(lines, MarginOverrideKind.None, 0m);

        totals.Amount.Should().Be(1000.00m);
        totals.MarginAmount.Should().Be(68.04m);
        totals.SalesAmount.Should().Be(1068.04m);
        totals.SalesAmount.Should().Be(included.Sum(line => line.Result.SalesAmount));   // F-12
        totals.Amount.Should().Be(included.Sum(line => line.Result.Amount));
        totals.MarginPercent.Should().Be(6.80m);
    }

    [Fact]
    public void Zusaetze_zaehlen_getrennt_und_Profit_und_Total_nie()
    {
        var totals = OfferCostCalculator.CalculateTotals(Sample(), MarginOverrideKind.None, 0m);

        totals.ExtrasSalesAmount.Should().Be(95.00m);
        totals.VatAmount.Should().Be(17.41m + 19.44m);   // nur inkludierte Zeilen
    }

    [Fact]
    public void Handwert_Marge_in_Prozent()
    {
        var totals = OfferCostCalculator.CalculateTotals(Sample(), MarginOverrideKind.Percent, 12.5m);

        totals.MarginAmount.Should().Be(125.00m);
        totals.MarginPercent.Should().Be(12.5m);
        totals.SalesAmount.Should().Be(1125.00m);
        totals.ExtrasSalesAmount.Should().Be(95.00m);
    }

    [Fact]
    public void Handwert_Marge_als_Betrag()
    {
        var totals = OfferCostCalculator.CalculateTotals(Sample(), MarginOverrideKind.Amount, 300m);

        totals.MarginAmount.Should().Be(300m);
        totals.MarginPercent.Should().Be(30m);
        totals.SalesAmount.Should().Be(1300m);
    }

    [Fact]
    public void Handwert_Gesamt()
    {
        var totals = OfferCostCalculator.CalculateTotals(Sample(), MarginOverrideKind.SalesAmount, 1500m);

        totals.MarginAmount.Should().Be(500m);
        totals.MarginPercent.Should().Be(50m);
        totals.SalesAmount.Should().Be(1500m);
    }

    [Fact]
    public void Handwert_Prozent_rundet_die_Marge_kaufmaennisch()
    {
        var lines = new[] { Calculated(Line(amount: 0.10m)) };

        var totals = OfferCostCalculator.CalculateTotals(lines, MarginOverrideKind.Percent, 5m);

        totals.MarginAmount.Should().Be(0.01m);   // roh 0.005
        totals.SalesAmount.Should().Be(0.11m);
    }

    [Theory]
    [InlineData(MarginOverrideKind.None, "0")]
    [InlineData(MarginOverrideKind.Percent, "10")]
    [InlineData(MarginOverrideKind.Amount, "100")]
    [InlineData(MarginOverrideKind.SalesAmount, "100")]
    public void Kosten_null_ergeben_keine_Ausnahme(MarginOverrideKind kind, string value)
    {
        var lines = new[] { Calculated(Line(quantity: 1m, salesPrice: 0m)) };

        var act = () => OfferCostCalculator.CalculateTotals(lines, kind, D(value));

        var totals = act.Should().NotThrow().Subject;
        totals.Amount.Should().Be(0m);
        if (kind != MarginOverrideKind.Percent)
        {
            totals.MarginPercent.Should().Be(0m);
        }
    }

    [Fact]
    public void Ohne_Zeilen_sind_alle_Summen_null()
    {
        var totals = OfferCostCalculator.CalculateTotals([], MarginOverrideKind.None, 0m);

        totals.Should().Be(new CostTotals(0m, 0m, 0m, 0m, 0m, 0m, 0m));
    }

    [Fact]
    public void Betrag_FW_nur_bei_einheitlicher_Waehrung()
    {
        var usd = Guid.NewGuid();
        var eur = Guid.NewGuid();
        var first = Line(quantity: 1m, priceForeign: 100m, rate: 0.9m);
        var second = Line(quantity: 1m, priceForeign: 50m, rate: 0.9m);
        var extra = Line(quantity: 1m, priceForeign: 70m, rate: 1.1m, isIncluded: false);

        OfferCostCalculator.CalculateTotals([Calculated(first, usd), Calculated(second, usd), Calculated(extra, eur)], MarginOverrideKind.None, 0m)
            .AmountForeign.Should().Be(150m);
        OfferCostCalculator.CalculateTotals([Calculated(first, usd), Calculated(second, eur)], MarginOverrideKind.None, 0m)
            .AmountForeign.Should().BeNull();   // F-15
        OfferCostCalculator.CalculateTotals([Calculated(first), Calculated(second)], MarginOverrideKind.None, 0m)
            .AmountForeign.Should().Be(150m);
    }

    [Fact]
    public void Wiederholte_Summenrechnung_aendert_die_MwSt_nicht()
    {
        var lines = Sample();
        var first = OfferCostCalculator.CalculateTotals(lines, MarginOverrideKind.None, 0m);

        var again = lines
            .Select(line => Calculated(Stored(line.Input, line.Result), line.CurrencyId))
            .ToList();

        OfferCostCalculator.CalculateTotals(again, MarginOverrideKind.None, 0m).Should().Be(first);
    }

    // ---- Freigabe -------------------------------------------------------------

    [Theory]
    [InlineData(null, "900", "100", false)]
    [InlineData("1000", "900", "100", true)]
    [InlineData("1000", "900", "100.01", false)]
    [InlineData("0", "0", "0", true)]
    public void Freigabe_gegen_Verkauf_und_Zusaetze(string? limit, string sales, string extras, bool expected)
    {
        decimal? value = limit is null ? null : D(limit);

        OfferCostCalculator.MayApprove(value, D(sales), D(extras)).Should().Be(expected);
    }

    private static decimal D(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
