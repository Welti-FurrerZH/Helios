using FluentAssertions;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>Abbildung der Offerte auf den Rechenkern (Entwurf Offerte 8.2, Vertrag 4.4).</summary>
public sealed class OfferPricingMappingTests
{
    [Fact]
    public void Der_Kopf_uebergibt_die_Rabattstufen_2_bis_4_als_0_und_ohne_Fremdwaehrung_den_Kurs_1()
    {
        var header = OfferPricingMapping.ToPriceHeader(PositionData.Terms(discountPercent: 7.5m, exchangeRate: 0.9345m), homeCurrencyIsChf: true);

        header.DiscountPercent.Should().Be(7.5m);
        header.Discount2Percent.Should().Be(0m);
        header.Discount3Percent.Should().Be(0m);
        header.Discount4Percent.Should().Be(0m);
        header.ExchangeRate.Should().Be(1m, "ohne Fremdwährung gilt der Kurs 1 (RK-11)");
        header.RoundTotalsToFiveCentimes.Should().BeTrue();
        header.IsFlatRate.Should().BeFalse();
    }

    [Fact]
    public void Der_Kopf_traegt_mit_Fremdwaehrung_den_vollen_Kurs_und_ohne_CHF_keine_5_Rappen()
    {
        var header = OfferPricingMapping.ToPriceHeader(
            PositionData.Terms(currencyId: PositionData.Euro, exchangeRate: 0.9345m, isFlatRate: true, flatTotal: 5000m, flatTotalForeign: 5350.45m),
            homeCurrencyIsChf: false);

        header.ExchangeRate.Should().Be(0.9345m);
        header.RoundTotalsToFiveCentimes.Should().BeFalse();
        header.IsFlatRate.Should().BeTrue();
        header.FlatTotal.Should().Be(5000m);
        header.FlatTotalForeign.Should().Be(5350.45m);
    }

    [Fact]
    public void Ohne_Fremdwaehrung_ist_der_Pauschalbetrag_in_Fremdwaehrung_der_Betrag_in_Hauswaehrung()
    {
        var header = OfferPricingMapping.ToPriceHeader(
            PositionData.Terms(isFlatRate: true, flatTotal: 1200m, flatTotalForeign: 999m),
            homeCurrencyIsChf: true);

        header.FlatTotalForeign.Should().Be(1200m);
    }

    [Fact]
    public void Ein_Kurs_von_0_gilt_als_1()
    {
        var terms = PositionData.Terms(currencyId: PositionData.Euro, exchangeRate: 0m);

        terms.EffectiveExchangeRate.Should().Be(1m);
        OfferPricingMapping.ToPriceHeader(terms, true).ExchangeRate.Should().Be(1m);
    }

    [Fact]
    public void Der_Kopf_aus_der_Offerte_liest_die_Preisangaben_der_Offerte()
    {
        var offer = Offer.Create(
            new OfferData { OfferDate = new DateOnly(2026, 11, 25), DepartmentId = Guid.NewGuid() },
            "3002026-1001",
            OfferId.New());
        offer.ChangePricing(new OfferPricingData(
            PriceListId: null,
            CurrencyId: PositionData.Euro,
            ExchangeRate: 0.9345m,
            IsFlatRate: false,
            FlatTotal: 0m,
            FlatTotalForeign: 0m,
            DiscountPercent: 5m));

        var header = OfferPricingMapping.ToPriceHeader(offer, homeCurrencyIsChf: true);

        header.Should().Be(new PriceHeader(5m, 0m, 0m, 0m, 0.9345m, true, false, 0m, 0m));
        OfferPricingMapping.Terms(offer).Should().Be(PositionData.Terms(5m, PositionData.Euro, 0.9345m));
    }

    [Fact]
    public void Die_Zeile_traegt_alle_Angaben_der_Position_und_ihre_Id_als_Schluessel()
    {
        var position = PositionData.Position(
            PriceLineKind.Rent,
            quantity: 1.5m,
            period: 2.25m,
            unitPrice: 33.33m,
            discountPercent: 10m,
            isDiscountAllowed: false,
            isFlatPrice: true,
            vatCodeId: PositionData.VatA,
            unitPriceForeign: 35.67m);

        var line = OfferPricingMapping.ToPriceLine(position, isOptionStage: true);

        line.Should().Be(new PriceLine(
            position.Id.Value,
            PriceLineKind.Rent,
            IsOptionStage: true,
            Quantity: 1.5m,
            Factor: 2.25m,
            UnitPrice: 33.33m,
            UnitPriceForeign: 35.67m,
            DiscountPercent: 10m,
            IsDiscountAllowed: false,
            IsFlatPrice: true,
            VatCodeId: PositionData.VatA));
    }

    [Fact]
    public void Preis_in_Fremdwaehrung_aus_dem_Preis_mit_vollem_Kurs()
    {
        var euro = PositionData.Terms(currencyId: PositionData.Euro, exchangeRate: 0.9345m);

        OfferPricingMapping.ForeignUnitPrice(100m, euro).Should().Be(107.01m);
        OfferPricingMapping.HomeUnitPrice(107.01m, euro).Should().Be(100m);
        OfferPricingMapping.ForeignUnitPrice(100m, PositionData.Terms()).Should().Be(100m, "ohne Fremdwährung derselbe Wert");
        OfferPricingMapping.HomeUnitPrice(55.55m, PositionData.Terms()).Should().Be(55.55m);
    }

    [Fact]
    public void Pauschalbetrag_in_CHF_eingegeben_ergibt_den_Betrag_in_Fremdwaehrung()
    {
        var (flatTotal, flatTotalForeign) = OfferPricingMapping.FlatTotals(5000m, 0m, false, PositionData.Euro, 0.9345m, true);

        flatTotal.Should().Be(5000m);
        flatTotalForeign.Should().Be(5350.45m);
    }

    [Fact]
    public void Pauschalbetrag_in_Fremdwaehrung_eingegeben_ergibt_den_Betrag_in_CHF_auf_5_Rappen()
    {
        OfferPricingMapping.FlatTotals(0m, 1001m, true, PositionData.Euro, 0.9345m, true)
            .Should().Be((935.45m, 1001m));
        OfferPricingMapping.FlatTotals(0m, 1001m, true, PositionData.Euro, 0.9345m, false)
            .Should().Be((935.43m, 1001m));
    }

    [Fact]
    public void Pauschalbetrag_ohne_Fremdwaehrung_steht_in_beiden_Feldern()
    {
        OfferPricingMapping.FlatTotals(1200m, 77m, true, null, 0.9345m, true).Should().Be((1200m, 1200m));
    }

    [Theory]
    [InlineData("CHF", true)]
    [InlineData(" chf ", true)]
    [InlineData("EUR", false)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void Hauswaehrung_CHF_und_unbekannte_Hauswaehrung_runden_auf_5_Rappen(string? isoCode, bool expected)
    {
        OfferPricingMapping.IsChf(isoCode).Should().Be(expected);
    }
}
