using FluentAssertions;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>
/// Zeilen- und Summenrechnung der Rechnung (Entwurf 4.5, 4.18): Pflichtfälle TR-01 bis TR-06 und die
/// Berichtigungen F-01 bis F-07. Hauswährung CHF, Kurs 1, Schalter mit Vorgaben, Satz A = 8.1 %.
/// </summary>
public sealed class InvoiceAmountsTests
{
    private static readonly PricingOptions Options = new();
    private static readonly Guid CodeA = Guid.Parse("0a000000-0000-0000-0000-00000000000a");
    private static readonly Guid CodeB = Guid.Parse("0b000000-0000-0000-0000-00000000000b");
    private const decimal RateA = 8.1m;

    private static InvoiceAmountsLine Line(
        PriceLineKind kind,
        decimal quantity,
        decimal price,
        decimal factor = 0m,
        decimal discount = 0m,
        Guid? vatCode = null,
        decimal? rate = RateA,
        decimal? priceForeign = null,
        bool discountAllowed = true,
        bool flatPrice = false,
        bool withoutCode = false) =>
        new(
            Guid.NewGuid(),
            kind,
            quantity,
            factor,
            price,
            priceForeign ?? price,
            discount,
            discountAllowed,
            flatPrice,
            withoutCode ? null : vatCode ?? CodeA,
            rate);

    private static InvoiceAmountsInput Input(
        IReadOnlyList<InvoiceAmountsLine> lines,
        decimal discount = 0m,
        decimal discount2 = 0m,
        decimal discount3 = 0m,
        decimal discount4 = 0m,
        decimal rate = 1m,
        bool chf = true,
        decimal advance = 0m,
        decimal advanceForeign = 0m) =>
        new(discount, discount2, discount3, discount4, rate, chf, advance, advanceForeign, lines);

    [Fact]
    public void TR01_Dienstleistung_mit_Rabatt_und_Verkauf_ergeben_Summen_MwSt_und_Rundung()
    {
        var service = Line(PriceLineKind.Service, 2m, 95m, factor: 3.5m, discount: 10m);
        var sales = Line(PriceLineKind.Sales, 3m, 12.35m);

        var result = InvoiceAmounts.Calculate(Input([service, sales]), Options);

        result.NetAmount.Should().Be(702.05m);
        result.DiscountAmount.Should().Be(66.50m);
        result.VatGroups.Should().ContainSingle().Which.Should().Be(new InvoiceVatGroup(CodeA, RateA, 635.55m, 51.48m, 635.55m, 51.48m));
        result.VatAmount.Should().Be(51.48m, "roh 51.47955");
        result.GrossAmount.Should().Be(687.05m, "roh 687.03, auf 5 Rappen");
        result.RoundingDifference.Should().Be(0.02m, "R-36: Betrag, der zum Gesamtbetrag führt");
        result.Lines.Select(line => line.VatAmount).Should().Equal(48.48m, 3.00m);
        result.Lines.Select(line => line.GrossAmount).Should().Equal(598.50m + 48.48m, 37.05m + 3.00m);
        result.PayableAmount.Should().Be(687.05m);
        result.LinesWithoutVatCode.Should().Be(0);
        result.GroupsWithoutRate.Should().Be(0);
    }

    [Fact]
    public void TR02_F06_Die_MwSt_wird_aus_der_Summe_je_Satz_gerechnet_nicht_je_Zeile()
    {
        var lines = Enumerable.Range(0, 3).Select(_ => Line(PriceLineKind.Sales, 1m, 0.55m)).ToList();

        var result = InvoiceAmounts.Calculate(Input(lines), Options);

        result.VatGroups.Single().BaseAmount.Should().Be(1.65m);
        result.VatAmount.Should().Be(0.13m, "roh 0.13365; je Zeile gerundet wären es 0.12 (F-06)");
        result.Lines.Select(line => line.VatAmount).Should().Equal(0.05m, 0.04m, 0.04m);
        result.Lines.Sum(line => line.VatAmount).Should().Be(result.VatAmount, "R-35: die Zeilen ergeben die Summe");
        result.GrossAmount.Should().Be(1.80m, "roh 1.78");
        result.RoundingDifference.Should().Be(0.02m);
    }

    [Fact]
    public void TR03_Zwei_Saetze_desselben_Codes_bilden_zwei_Gruppen()
    {
        var before = Line(PriceLineKind.Sales, 1m, 100m, rate: 7.7m);
        var after = Line(PriceLineKind.Sales, 1m, 100m, rate: 8.1m);

        var result = InvoiceAmounts.Calculate(Input([before, after]), Options);

        result.VatGroups.Should().Equal(
            new InvoiceVatGroup(CodeA, 8.1m, 100m, 8.10m, 100m, 8.10m),
            new InvoiceVatGroup(CodeA, 7.7m, 100m, 7.70m, 100m, 7.70m));
        result.VatAmount.Should().Be(15.80m);
        result.GrossAmount.Should().Be(215.80m);
        result.RoundingDifference.Should().Be(0m);
    }

    [Fact]
    public void TR04_R48_Fremdwaehrung_rechnet_aus_dem_Fremdwaehrungspreis_und_rundet_nie_auf_5_Rappen()
    {
        const decimal rate = 0.9345m;
        var priceForeign = InvoiceAmounts.PriceToForeign(100m, rate);
        var line = Line(PriceLineKind.Sales, 7m, 100m, discount: 10m, priceForeign: priceForeign);

        var result = InvoiceAmounts.Calculate(Input([line], rate: rate), Options);

        priceForeign.Should().Be(107.01m);
        result.Lines.Single().Home.Total.Should().Be(630.00m);
        result.Lines.Single().Foreign.Total.Should().Be(674.16m);
        result.VatAmount.Should().Be(51.03m);
        result.VatAmountForeign.Should().Be(54.61m, "roh 54.60696");
        result.GrossAmount.Should().Be(681.05m, "roh 681.03; die 5-Rappen-Rundung gilt für die Hauswährung auch bei Fremdwährung");
        result.GrossAmountForeign.Should().Be(728.77m);
        result.Lines.Single().VatAmountForeign.Should().Be(54.61m);
        result.Lines.Single().GrossAmountForeign.Should().Be(728.77m);
    }

    [Theory]
    [InlineData(400, 600)]
    [InlineData(1200, 0)]
    public void TR05_R37_Zahlbetrag_ist_Gesamtbetrag_minus_Akonto_mindestens_0(int advance, int payable)
    {
        var line = Line(PriceLineKind.Sales, 1m, 1000m, rate: 0m);

        var result = InvoiceAmounts.Calculate(Input([line], advance: advance, advanceForeign: advance), Options);

        result.GrossAmount.Should().Be(1000.00m, "das Akonto mindert den Gesamtbetrag nicht (R-51)");
        result.PayableAmount.Should().Be(payable);
        result.PayableAmountForeign.Should().Be(payable);
    }

    [Fact]
    public void TR06_R43_F17_Ein_Code_ohne_Satz_rechnet_ohne_MwSt_wird_gemeldet_und_verhindert_das_Abschliessen()
    {
        var line = Line(PriceLineKind.Sales, 2m, 50m, rate: null);

        var result = InvoiceAmounts.Calculate(Input([line]), Options);

        result.VatAmount.Should().Be(0m);
        result.GrossAmount.Should().Be(100m);
        result.GroupsWithoutRate.Should().Be(1, "das Original rechnete stillschweigend mit 0 % (F-17)");
        result.VatGroups.Should().ContainSingle().Which.Should().Be(new InvoiceVatGroup(CodeA, null, 100m, 0m, 100m, 0m));
        InvoiceStatusRules.CanFinalize(35, result).Should().BeFalse();
    }

    [Fact]
    public void Ein_Satz_von_0_Prozent_ist_ein_gueltiger_Satz()
    {
        var result = InvoiceAmounts.Calculate(Input([Line(PriceLineKind.Sales, 1m, 80m, rate: 0m)]), Options);

        result.GroupsWithoutRate.Should().Be(0);
        result.VatGroups.Single().RatePercent.Should().Be(0m);
        InvoiceStatusRules.CanFinalize(35, result).Should().BeTrue();
    }

    [Fact]
    public void Positionen_ohne_Code_zaehlen_zum_Total_tragen_keine_MwSt_und_werden_gemeldet()
    {
        var withCode = Line(PriceLineKind.Sales, 1m, 100m);
        var withoutCode = Line(PriceLineKind.Sales, 1m, 50m, withoutCode: true);

        var result = InvoiceAmounts.Calculate(Input([withCode, withoutCode]), Options);

        result.LinesWithoutVatCode.Should().Be(1);
        result.VatAmount.Should().Be(8.10m);
        result.GrossAmount.Should().Be(158.10m);
        result.VatGroups.Should().HaveCount(2);
        result.VatGroups[^1].Should().Be(new InvoiceVatGroup(null, null, 50m, 0m, 50m, 0m));
        result.Lines[1].VatAmount.Should().Be(0m);
        InvoiceStatusRules.CanFinalize(35, result).Should().BeFalse();
    }

    [Fact]
    public void R38_Ohne_Positionen_sind_alle_Betraege_0_und_die_Rechnung_ist_nicht_abschliessbar()
    {
        var result = InvoiceAmounts.Calculate(Input([], discount: 10m, advance: 50m), Options);

        result.Should().BeEquivalentTo(InvoiceAmountsResult.Empty);
        InvoiceStatusRules.CanFinalize(35, result).Should().BeFalse();
    }

    [Fact]
    public void F01_Gerundet_wird_kaufmaennisch_nicht_zur_geraden_Ziffer()
    {
        // 1 × 0.125 = 0.125: zur geraden Ziffer wären es 0.12.
        var result = InvoiceAmounts.Calculate(Input([Line(PriceLineKind.Sales, 1m, 0.125m, rate: 0m)], chf: false), Options);

        result.NetAmount.Should().Be(0.13m);
        decimal.Round(0.125m, 2).Should().Be(0.12m, "so rundete das Original im Client");
    }

    [Fact]
    public void F02_F03_Jede_Rabattstufe_wird_einzeln_gerundet_und_die_Summe_aus_den_gerundeten_Zeilenwerten_gebildet()
    {
        // N = 33.33; D1 = R2(3.333) = 3.33; D2 = R2(30.00 × 3.5 %) = 1.05; D3 = R2(28.95 × 1.5 %) = R2(0.43425) = 0.43;
        // D4 = R2(28.52 × 0.5 %) = R2(0.1426) = 0.14.
        var lines = Enumerable.Range(0, 3).Select(_ => Line(PriceLineKind.Sales, 1m, 33.33m, discount: 10m, rate: 0m)).ToList();

        var result = InvoiceAmounts.Calculate(Input(lines, discount2: 3.5m, discount3: 1.5m, discount4: 0.5m, chf: false), Options);

        var first = result.Lines[0].Home;
        (first.Discount1, first.Discount2, first.Discount3, first.Discount4).Should().Be((3.33m, 1.05m, 0.43m, 0.14m));
        first.Total.Should().Be(33.33m - 3.33m - 1.05m - 0.43m - 0.14m);
        result.DiscountAmount.Should().Be(3 * (3.33m + 1.05m + 0.43m + 0.14m), "Summe der gerundeten Zeilenwerte (R-32)");
        result.NetAmount.Should().Be(99.99m);
        result.GrossAmount.Should().Be(result.NetAmount - result.DiscountAmount);
    }

    [Fact]
    public void F04_R39_Der_Gesamtrabatt_gilt_nur_fuer_rabattberechtigte_Zeilen_die_Stufen_2_bis_4_fuer_alle()
    {
        var allowed = Line(PriceLineKind.Sales, 1m, 100m, discount: 5m, rate: 0m);
        var notAllowed = Line(PriceLineKind.Sales, 1m, 100m, discount: 5m, rate: 0m, discountAllowed: false);

        var result = InvoiceAmounts.Calculate(Input([allowed, notAllowed], discount: 20m, discount2: 10m, chf: false), Options);

        result.Lines[0].EffectiveDiscountPercent.Should().Be(20m, "P1 ≠ 0 gilt für jede berechtigte Zeile (V RK-4)");
        result.Lines[0].Home.Discount1.Should().Be(20m);
        result.Lines[0].Home.Discount2.Should().Be(8m);
        result.Lines[1].EffectiveDiscountPercent.Should().Be(0m);
        result.Lines[1].Home.Discount1.Should().Be(0m);
        result.Lines[1].Home.Discount2.Should().Be(10m);
    }

    [Fact]
    public void F05_R30_Pauschalpreis_und_Art_bestimmen_ob_Stunden_oder_Periode_zaehlen()
    {
        var service = Line(PriceLineKind.Service, 2m, 10m, factor: 3m, rate: 0m);
        var flat = Line(PriceLineKind.Service, 2m, 10m, factor: 3m, rate: 0m, flatPrice: true);
        var rent = Line(PriceLineKind.Rent, 2m, 10m, factor: 1.5m, rate: 0m);
        var sales = Line(PriceLineKind.Sales, 2m, 10m, factor: 3m, rate: 0m);

        var result = InvoiceAmounts.Calculate(Input([service, flat, rent, sales], chf: false), Options);

        result.Lines.Select(line => line.Home.Net).Should().Equal(60m, 20m, 30m, 20m);
    }

    [Fact]
    public void F06_Mehr_als_drei_Saetze_werden_alle_ausgewiesen_hoechster_zuerst()
    {
        var rates = new[] { 2.6m, 8.1m, 3.8m, 7.7m, 0m };
        var lines = rates.Select(rate => Line(PriceLineKind.Sales, 1m, 100m, vatCode: rate == 0m ? CodeB : CodeA, rate: rate)).ToList();

        var result = InvoiceAmounts.Calculate(Input(lines), Options);

        result.VatGroups.Select(group => group.RatePercent).Should().Equal(8.1m, 7.7m, 3.8m, 2.6m, 0m);
        result.VatAmount.Should().Be(8.10m + 7.70m + 3.80m + 2.60m);
        result.VatGroups.Sum(group => group.BaseAmount).Should().Be(500m);
    }

    [Fact]
    public void R35_Die_Differenz_der_Gruppe_geht_an_die_Zeile_mit_dem_groessten_Betrag()
    {
        // T = 0.55, 9.99, 0.55 → je Zeile 0.04, 0.81, 0.04 = 0.89; Gruppe R2(11.09 × 8.1 %) = R2(0.89829) = 0.90.
        var lines = new[] { Line(PriceLineKind.Sales, 1m, 0.55m), Line(PriceLineKind.Sales, 1m, 9.99m), Line(PriceLineKind.Sales, 1m, 0.55m) };

        var result = InvoiceAmounts.Calculate(Input(lines), Options);

        result.VatAmount.Should().Be(0.90m);
        result.Lines.Select(line => line.VatAmount).Should().Equal(0.04m, 0.82m, 0.04m);
    }

    [Fact]
    public void F07_R65_Es_gibt_einen_einzigen_Zahlbetrag_auch_in_Fremdwaehrung()
    {
        const decimal rate = 0.95m;
        var line = Line(PriceLineKind.Sales, 1m, 950m, rate: 0m, priceForeign: 1000m);
        var advanceForeign = InvoiceAmounts.AdvanceToForeign(190m, rate);

        var result = InvoiceAmounts.Calculate(Input([line], rate: rate, advance: 190m, advanceForeign: advanceForeign), Options);

        advanceForeign.Should().Be(200m);
        result.PayableAmount.Should().Be(760m);
        result.PayableAmountForeign.Should().Be(800m, "GrossForeign − AdvanceForeign");
        InvoiceAmounts.AdvanceFromForeign(200m, rate, roundToFiveCentimes: true).Should().Be(190m);
        InvoiceAmounts.PriceFromForeign(1000m, rate).Should().Be(950m);
    }

    [Fact]
    public void Das_Ergebnis_traegt_die_Schluessel_der_Eingabe_in_derselben_Reihenfolge()
    {
        var lines = new[] { Line(PriceLineKind.Fee, 1m, 5m), Line(PriceLineKind.Other, 2m, 7m, withoutCode: true), Line(PriceLineKind.Sales, 1m, 9m, rate: null) };

        var result = InvoiceAmounts.Calculate(Input(lines), Options);

        result.Lines.Select(line => line.Key).Should().Equal(lines.Select(line => line.Key));
    }

    [Fact]
    public void Der_Rechenkern_von_Offerte_und_Auftrag_liefert_dieselben_Zeilen_und_Summen()
    {
        var lines = new[]
        {
            Line(PriceLineKind.Service, 2m, 95m, factor: 3.5m, discount: 10m),
            Line(PriceLineKind.Fee, 1m, 40m, discount: 10m),
            Line(PriceLineKind.Sales, 3m, 12.35m, discountAllowed: false),
        };
        var header = new PriceHeader(0m, 2m, 0m, 0m, 1m, true, false, 0m, 0m);
        var priceLines = lines.Select(line => new PriceLine(
            line.Key, line.Kind, false, line.Quantity, line.Factor, line.UnitPrice, line.UnitPriceForeign, line.DiscountPercent,
            line.IsDiscountAllowed, line.IsFlatPrice, line.VatCodeId)).ToList();

        var expected = PriceCalculator.Calculate(header, priceLines, Options);
        var result = InvoiceAmounts.Calculate(Input(lines, discount2: 2m), Options);

        result.Lines.Select(line => line.Home).Should().Equal(expected.Lines.Select(line => line.Home));
        result.NetAmount.Should().Be(expected.LineTotals.Home.Net);
        result.DiscountAmount.Should().Be(expected.LineTotals.Home.Discount);
        result.Lines[1].EffectiveDiscountPercent.Should().Be(0m, "ein Rabatt der Zeile gilt bei Gebühren ohne Gesamtrabatt nicht (V RK-4)");
    }
}
