using FluentAssertions;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>
/// Rechen-Anbindung: Pflichtfälle des Entwurfs Offerte 4.10, gerechnet über die Abbildung und den
/// gemeinsamen Rechenkern (Testfälle des Vertrags 4.5 in der Form der Offerte).
/// </summary>
public sealed class OfferRecalculationTests
{
    private readonly OfferTotals _totals = OfferTotals.Create(PositionData.OfferId);

    [Fact]
    public void Dienstleistung_rechnet_Menge_mal_Stunden_mal_Preis_und_den_Rabatt_der_Zeile()
    {
        var service = PositionData.ServiceT05();

        PositionData.Recalculate(PositionData.Terms(), _totals, [service]);

        service.NetAmount.Should().Be(665.00m);
        service.DiscountAmount.Should().Be(66.50m);
        service.TotalAmount.Should().Be(598.50m);
        service.DiscountPercent.Should().Be(10m);
        service.TotalAmountForeign.Should().Be(598.50m, "ohne Fremdwährung tragen die Fremdwährungsfelder dieselben Werte");
    }

    [Fact]
    public void Pauschalpreis_laesst_die_Stunden_weg()
    {
        var service = PositionData.Position(PriceLineKind.Service, 2m, 3.5m, 95m, 10m, isFlatPrice: true);

        PositionData.Recalculate(PositionData.Terms(), _totals, [service]);

        service.NetAmount.Should().Be(190.00m);
        service.DiscountAmount.Should().Be(19.00m);
        service.TotalAmount.Should().Be(171.00m);
    }

    [Fact]
    public void Miete_rundet_je_Zeile_auf_Rappen()
    {
        var rent = PositionData.RentT08();

        PositionData.Recalculate(PositionData.Terms(), _totals, [rent]);

        rent.NetAmount.Should().Be(112.49m);
        rent.DiscountAmount.Should().Be(11.25m);
        rent.TotalAmount.Should().Be(101.24m);
    }

    [Fact]
    public void Gebuehr_ohne_Gesamtrabatt_bleibt_ohne_Rabatt_und_speichert_den_wirksamen_Rabatt_0()
    {
        var fee = PositionData.Position(PriceLineKind.Fee, 1m, 0m, 200m, discountPercent: 10m);

        PositionData.Recalculate(PositionData.Terms(), _totals, [fee]);

        fee.TotalAmount.Should().Be(200.00m);
        fee.DiscountPercent.Should().Be(0m, "gespeichert wird r* (RK-4)");
    }

    [Fact]
    public void Gebuehr_erhaelt_den_Gesamtrabatt_wenn_der_Artikel_rabattberechtigt_ist()
    {
        var fee = PositionData.Position(PriceLineKind.Fee, 1m, 0m, 200m);
        var notAllowed = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 100m, discountPercent: 10m, isDiscountAllowed: false);

        PositionData.Recalculate(PositionData.Terms(discountPercent: 5m), _totals, [fee, notAllowed]);

        fee.DiscountPercent.Should().Be(5m);
        fee.DiscountAmount.Should().Be(10.00m);
        fee.TotalAmount.Should().Be(190.00m);
        notAllowed.DiscountPercent.Should().Be(0m);
        notAllowed.TotalAmount.Should().Be(100.00m);
    }

    [Fact]
    public void Mit_ausgeschaltetem_Schalter_traegt_die_Gebuehr_keinen_Gesamtrabatt()
    {
        var fee = PositionData.Position(PriceLineKind.Fee, 1m, 0m, 200m);

        PositionData.Recalculate(
            PositionData.Terms(discountPercent: 5m),
            _totals,
            [fee],
            options: new PricingOptions(HeaderDiscountAppliesToFees: false));

        fee.TotalAmount.Should().Be(200.00m);
    }

    [Fact]
    public void Summen_rechnen_aus_den_gerundeten_Zeilen_und_runden_das_Total_auf_5_Rappen()
    {
        PositionData.Recalculate(PositionData.Terms(), _totals, [PositionData.ServiceT05(), PositionData.SalesT07(), PositionData.RentT08()]);

        _totals.SubtotalAmount.Should().Be(814.54m);
        _totals.DiscountAmount.Should().Be(77.75m);
        _totals.TotalExclVat.Should().Be(736.80m, "736.79 auf 5 Rappen");
        _totals.IsLegacySnapshot.Should().BeFalse();
        _totals.CalculatedAt.Should().Be(PositionData.Now);
    }

    [Theory]
    [InlineData(true, 1234.55)]
    [InlineData(false, 1234.57)]
    public void Fuenf_Rappen_gelten_nur_bei_Hauswaehrung_CHF(bool homeCurrencyIsChf, double expected)
    {
        var sales = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 1234.57m);

        PositionData.Recalculate(PositionData.Terms(), _totals, [sales], homeCurrencyIsChf);

        _totals.TotalExclVat.Should().Be((decimal)expected);
    }

    [Fact]
    public void MwSt_je_Code_aus_der_ungerundeten_Basis_und_Total_inkl_MwSt_auf_5_Rappen()
    {
        PositionData.Recalculate(
            PositionData.Terms(),
            _totals,
            [PositionData.ServiceT05(PositionData.VatA), PositionData.SalesT07(PositionData.VatB), PositionData.RentT08(PositionData.VatA)]);

        _totals.VatLines().Should().Equal(
            new VatLine(PositionData.VatA, 8.1m, 699.74m, 56.68m),
            new VatLine(PositionData.VatB, 2.6m, 37.05m, 0.96m));
        _totals.VatAmount.Should().Be(57.64m);
        _totals.TotalInclVat.Should().Be(794.45m);
        _totals.VatCodesWithoutRate.Should().BeEmpty();
        _totals.LinesWithoutVatCode.Should().Be(0);
    }

    [Fact]
    public void Ein_Code_ohne_Satz_und_eine_Position_ohne_Code_werden_gemeldet_und_zaehlen_ohne_MwSt()
    {
        var withoutCode = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 10m);

        PositionData.Recalculate(
            PositionData.Terms(),
            _totals,
            [PositionData.ServiceT05(PositionData.VatA), PositionData.SalesT07(PositionData.VatWithoutRate), withoutCode]);

        _totals.VatLines().Should().ContainSingle().Which.Should().Be(new VatLine(PositionData.VatA, 8.1m, 598.50m, 48.48m));
        _totals.VatCodesWithoutRate.Should().Equal(PositionData.VatWithoutRate);
        _totals.LinesWithoutVatCode.Should().Be(1);
        _totals.TotalInclVat.Should().Be(694.05m, "R5(598.50 + 37.05 + 10.00 + 48.48)");
    }

    [Fact]
    public void Preis_in_Fremdwaehrung_entsteht_beim_Waehlen_der_Waehrung_aus_dem_Preis()
    {
        var sales = PositionData.Position(PriceLineKind.Sales, 7m, 0m, 100m, discountPercent: 10m);
        PositionData.Recalculate(PositionData.Terms(), _totals, [sales]);

        PositionData.Recalculate(PositionData.Terms(currencyId: PositionData.Euro, exchangeRate: 0.9345m), _totals, [sales]);

        sales.UnitPriceForeign.Should().Be(107.01m);
        sales.NetAmount.Should().Be(700.00m);
        sales.TotalAmount.Should().Be(630.00m);
        sales.NetAmountForeign.Should().Be(749.07m);
        sales.DiscountAmountForeign.Should().Be(74.91m);
        sales.TotalAmountForeign.Should().Be(674.16m, "aus dem Preis in Fremdwährung, nicht 700 / 0.9345");
        _totals.TotalExclVatForeign.Should().Be(674.16m);
        _totals.CalculatedCurrencyId.Should().Be(PositionData.Euro);
        _totals.CalculatedExchangeRate.Should().Be(0.9345m);
    }

    [Fact]
    public void Ein_neuer_Kurs_bildet_die_Preise_in_Fremdwaehrung_neu()
    {
        var sales = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 100m);
        PositionData.Recalculate(PositionData.Terms(currencyId: PositionData.Euro, exchangeRate: 0.9345m), _totals, [sales]);

        PositionData.Recalculate(PositionData.Terms(currencyId: PositionData.Euro, exchangeRate: 0.95m), _totals, [sales]);

        sales.UnitPriceForeign.Should().Be(105.26m);
        sales.TotalAmountForeign.Should().Be(105.26m);
    }

    [Fact]
    public void Ein_eingegebener_Preis_in_Fremdwaehrung_bleibt_bei_gleichem_Kurs_stehen()
    {
        var terms = PositionData.Terms(currencyId: PositionData.Dollar, exchangeRate: 0.0062m);
        var sales = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 6.20m);
        PositionData.Recalculate(terms, _totals, [sales]);

        // Eingabe in Fremdwährung: p = R2(pf × k) = R2(6.2062) = 6.21; p / k ergäbe 1001.61.
        sales.Change(new OfferPositionValues(1m, 0m, OfferPricingMapping.HomeUnitPrice(1001m, terms), 1001m, 0m));
        PositionData.Recalculate(terms, _totals, [sales]);

        sales.UnitPrice.Should().Be(6.21m);
        sales.UnitPriceForeign.Should().Be(1001m);
        sales.TotalAmountForeign.Should().Be(1001m);
    }

    [Fact]
    public void Ohne_Fremdwaehrung_traegt_jede_Position_ihren_Preis_auch_in_Fremdwaehrung()
    {
        var sales = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 100m, unitPriceForeign: 107.01m);

        PositionData.Recalculate(PositionData.Terms(), _totals, [sales]);

        sales.UnitPriceForeign.Should().Be(100m);
        sales.TotalAmountForeign.Should().Be(100m);
    }

    [Fact]
    public void Gesamtrabatt_von_5_auf_0_setzt_den_Rabatt_berechtigter_Zeilen_auf_0()
    {
        var service = PositionData.ServiceT05();
        var notAllowed = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 100m, isDiscountAllowed: false);
        PositionData.Recalculate(PositionData.Terms(discountPercent: 5m), _totals, [service, notAllowed]);
        service.DiscountPercent.Should().Be(5m);
        service.DiscountAmount.Should().Be(33.25m);

        PositionData.Recalculate(PositionData.Terms(), _totals, [service, notAllowed]);

        service.DiscountPercent.Should().Be(0m, "RK-7");
        service.TotalAmount.Should().Be(665.00m);
        notAllowed.DiscountPercent.Should().Be(0m);
    }

    [Fact]
    public void Ohne_Wechsel_des_Gesamtrabatts_bleibt_der_Rabatt_der_Zeile()
    {
        var service = PositionData.ServiceT05();

        PositionData.Recalculate(PositionData.Terms(), _totals, [service]);
        PositionData.Recalculate(PositionData.Terms(), _totals, [service]);

        service.DiscountPercent.Should().Be(10m);
    }

    [Fact]
    public void Positionen_optionaler_Etappen_zaehlen_zum_Total_und_werden_getrennt_ausgewiesen()
    {
        var option = PositionData.ServiceT05(stageId: PositionData.OptionStage);
        var fixedLine = PositionData.SalesT07();

        PositionData.Recalculate(PositionData.Terms(), _totals, [option, fixedLine]);

        _totals.TotalExclVat.Should().Be(635.55m);
        _totals.OptionTotalAmount.Should().Be(598.50m);
    }

    [Fact]
    public void Mit_ausgeschaltetem_Schalter_zaehlen_optionale_Etappen_nicht_zum_Total()
    {
        var option = PositionData.ServiceT05(stageId: PositionData.OptionStage);
        var fixedLine = PositionData.SalesT07();

        PositionData.Recalculate(PositionData.Terms(), _totals, [option, fixedLine], options: new PricingOptions(OptionStagesCountInTotal: false));

        _totals.TotalExclVat.Should().Be(37.05m);
        _totals.OptionTotalAmount.Should().Be(598.50m);
    }

    [Fact]
    public void Pauschal_mit_Positionen_verteilt_den_Pauschalbetrag_auf_die_MwSt_Codes()
    {
        var a = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 600m, vatCodeId: PositionData.VatA);
        var b = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 200m, vatCodeId: PositionData.VatB);

        PositionData.Recalculate(PositionData.Terms(isFlatRate: true, flatTotal: 1000m), _totals, [a, b]);

        _totals.SubtotalAmount.Should().Be(0m);
        _totals.DiscountAmount.Should().Be(0m);
        _totals.TotalExclVat.Should().Be(1000m);
        _totals.VatLines().Should().Equal(
            new VatLine(PositionData.VatA, 8.1m, 750.00m, 60.75m),
            new VatLine(PositionData.VatB, 2.6m, 250.00m, 6.50m));
        _totals.VatAmount.Should().Be(67.25m);
        _totals.TotalInclVat.Should().Be(1067.25m);
        a.TotalAmount.Should().Be(600m, "die Zeilen werden weiter gerechnet");
    }

    [Fact]
    public void Pauschal_ohne_Positionen_hat_keine_MwSt_und_kein_Total_inkl_MwSt()
    {
        PositionData.Recalculate(PositionData.Terms(isFlatRate: true, flatTotal: 1000m), _totals, []);

        _totals.TotalExclVat.Should().Be(1000m);
        _totals.VatTotals.Should().BeEmpty();
        _totals.VatAmount.Should().Be(0m);
        _totals.TotalInclVat.Should().BeNull();
    }

    [Fact]
    public void Ohne_Positionen_sind_alle_Summen_0()
    {
        PositionData.Recalculate(PositionData.Terms(), _totals, [PositionData.ServiceT05(PositionData.VatA)]);

        PositionData.Recalculate(PositionData.Terms(), _totals, []);

        _totals.SubtotalAmount.Should().Be(0m);
        _totals.DiscountAmount.Should().Be(0m);
        _totals.TotalExclVat.Should().Be(0m);
        _totals.VatAmount.Should().Be(0m);
        _totals.TotalInclVat.Should().Be(0m);
        _totals.VatTotals.Should().BeEmpty();
    }

    [Fact]
    public void Wiederholte_Rechnung_aendert_nichts()
    {
        var positions = new[] { PositionData.ServiceT05(PositionData.VatA), PositionData.SalesT07(PositionData.VatB) };
        var terms = PositionData.Terms(discountPercent: 3m, currencyId: PositionData.Euro, exchangeRate: 0.9345m);

        var first = PositionData.Recalculate(terms, _totals, positions);
        var second = PositionData.Recalculate(terms, _totals, positions);

        second.Prices.Totals.Should().Be(first.Prices.Totals);
        second.Vat.VatAmount.Should().Be(first.Vat.VatAmount);
        positions[0].UnitPriceForeign.Should().Be(101.66m);
    }
}
