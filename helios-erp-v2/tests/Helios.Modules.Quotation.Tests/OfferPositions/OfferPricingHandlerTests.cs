using FluentAssertions;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>
/// Kasten «Währung und Beträge», Neuberechnung von aussen, Teilnahme an Kopie und Löschen von
/// Etappen, Leser (Entwurf Offerte 4.3 bis 4.5, 5.3, 5.5, 8.1, 8.2).
/// </summary>
public sealed class OfferPricingHandlerTests
{
    private readonly PositionTestWorld _world = new();

    private ChangeOfferPricing Change(OfferPricingInput input, uint? version = null) =>
        new(_world.Offer.Id.Value, version ?? _world.Offer.Version, input);

    private async Task<OfferPosition> SalesAsync(decimal price, Guid? vatCodeId = null)
    {
        var item = _world.Catalog.Add(1, "V-" + _world.Positions.All.Count, vatCodeId: vatCodeId);
        _world.Prices.Price(item.ItemId, price);
        await _world.AddAsync(PriceLineKind.Sales, item);
        return _world.Positions.All[^1];
    }

    // ---- Währung und Kurs ------------------------------------------------------------------

    [Fact]
    public async Task Waehlen_der_Waehrung_liest_den_Kurs_am_Offertdatum_und_bildet_die_Preise_in_Fremdwaehrung()
    {
        var position = await SalesAsync(100m);

        var result = await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Notices.Should().BeEmpty();
        _world.Currencies.Requests.Should().Equal((PositionData.Euro, PositionTestWorld.OfferDate));
        _world.Offer.CurrencyId.Should().Be(PositionData.Euro);
        _world.Offer.ExchangeRate.Should().Be(0.9345m);
        position.UnitPriceForeign.Should().Be(107.01m);
        _world.OfferTotals!.TotalExclVatForeign.Should().Be(107.01m);
        _world.Offers.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Die_Hauswaehrung_gilt_als_keine_Fremdwaehrung()
    {
        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionTestCurrencies.Franc)), default);

        _world.Offer.CurrencyId.Should().BeNull();
        _world.Offer.ExchangeRate.Should().Be(1m);
    }

    [Fact]
    public async Task Ohne_Kursperiode_gilt_der_Kurs_der_Waehrung_mit_Hinweis()
    {
        _world.Currencies.Rates[PositionData.Euro] = new OfferExchangeRate(PositionData.Euro, "EUR", false, 0.95m, Found: false);

        var result = await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);

        result.Value.Notices.Should().ContainSingle().Which.Should().Contain("EUR").And.Contain("20.11.2026");
        _world.Offer.ExchangeRate.Should().Be(0.95m);
    }

    [Fact]
    public async Task Ohne_jeden_Kurs_laesst_sich_die_Waehrung_nicht_waehlen()
    {
        _world.Currencies.Rates[PositionData.Euro] = new OfferExchangeRate(PositionData.Euro, "EUR", false, 0m, Found: false);

        var result = await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(OfferPositionRules.NoExchangeRate);
        _world.Offer.CurrencyId.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Kursquelle_laesst_sich_keine_Fremdwaehrung_waehlen()
    {
        var result = await _world.PricingHandler(currencies: UnavailablePorts.Currencies)
            .Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(UnavailablePorts.UnavailableRule("offer_currency_rates"));
    }

    [Fact]
    public async Task Ein_Kurs_von_Hand_gilt_bei_gleicher_Waehrung()
    {
        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);
        var position = await SalesAsync(100m);
        _world.Currencies.Requests.Clear();

        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro, exchangeRate: 0.95m)), default);

        _world.Currencies.Requests.Should().BeEmpty();
        _world.Offer.ExchangeRate.Should().Be(0.95m);
        position.UnitPriceForeign.Should().Be(105.26m);
    }

    [Fact]
    public async Task Kurs_aktualisieren_liest_den_Kurs_neu()
    {
        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);
        var position = await SalesAsync(100m);
        _world.Currencies.Rates[PositionData.Euro] = new OfferExchangeRate(PositionData.Euro, "EUR", false, 0.9m, true);

        var result = await _world.RefreshHandler().Handle(new RefreshOfferExchangeRate(_world.Offer.Id.Value, _world.Offer.Version), default);

        result.IsSuccess.Should().BeTrue();
        _world.Offer.ExchangeRate.Should().Be(0.9m);
        position.UnitPriceForeign.Should().Be(111.11m);
    }

    [Fact]
    public async Task Kurs_aktualisieren_ohne_Fremdwaehrung_wird_abgelehnt()
    {
        var result = await _world.RefreshHandler().Handle(new RefreshOfferExchangeRate(_world.Offer.Id.Value, _world.Offer.Version), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(OfferPositionRules.NoForeignCurrency);
    }

    [Fact]
    public async Task Eine_veraltete_Versionsmarke_des_Kopfs_ist_ein_Konflikt()
    {
        var result = await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(discountPercent: 5m), _world.Offer.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _world.Offer.DiscountPercent.Should().Be(0m);
    }

    // ---- Gesamtrabatt und Pauschal ---------------------------------------------------------

    [Fact]
    public async Task Gesamtrabatt_wirkt_auf_berechtigte_Positionen_und_von_5_auf_0_setzt_er_deren_Rabatt_auf_0()
    {
        var position = await SalesAsync(100m);
        await _world.UpdateHandler().Handle(
            new UpdateOfferPosition(_world.Offer.Id.Value, position.Id.Value, position.Version, new OfferPositionInput(1m, 0m, 100m, null, 10m)), default);

        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(discountPercent: 5m)), default);
        position.DiscountPercent.Should().Be(5m);
        _world.OfferTotals!.DiscountAmount.Should().Be(5m);

        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing()), default);
        position.DiscountPercent.Should().Be(0m);
        _world.OfferTotals.TotalExclVat.Should().Be(100m);
    }

    [Fact]
    public async Task Pauschal_in_Fremdwaehrung_eingegeben_ergibt_den_Betrag_in_CHF_auf_5_Rappen()
    {
        await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro)), default);
        await SalesAsync(600m, PositionData.VatA);

        await _world.PricingHandler().Handle(
            Change(PositionTestWorld.Pricing(currencyId: PositionData.Euro, isFlatRate: true, flatTotalForeign: 1001m, flatTotalInForeignCurrency: true)),
            default);

        _world.Offer.FlatTotal.Should().Be(935.45m);
        _world.Offer.FlatTotalForeign.Should().Be(1001m);
        _world.OfferTotals!.TotalExclVat.Should().Be(935.45m);
        _world.OfferTotals.SubtotalAmount.Should().Be(0m);
        _world.OfferTotals.VatAmount.Should().Be(75.77m, "R2(935.45 × 8.1 %)");
    }

    [Fact]
    public async Task Pauschal_ohne_Betrag_wird_von_der_Offerte_abgelehnt()
    {
        var result = await _world.PricingHandler().Handle(Change(PositionTestWorld.Pricing(isFlatRate: true)), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be("quotation.offer.flat_total_required");
    }

    [Fact]
    public async Task Ohne_Hauswaehrung_CHF_wird_nicht_auf_5_Rappen_gerundet()
    {
        _world.Currencies.HomeIsoCode = "EUR";

        await SalesAsync(1234.57m);

        _world.OfferTotals!.TotalExclVat.Should().Be(1234.57m);
    }

    // ---- Neuberechnung von aussen (IOfferRecalculator) -------------------------------------

    [Fact]
    public async Task Die_Neuberechnung_des_Kerns_folgt_dem_geaenderten_Kopf()
    {
        var position = await SalesAsync(100m);
        _world.Offer.ChangePricing(_world.Offer.ToPricingData() with { DiscountPercent = 10m });

        await _world.Recalculator().RecalculateAsync(_world.Offer.Id, default);

        position.TotalAmount.Should().Be(90m);
        _world.OfferTotals!.TotalExclVat.Should().Be(90m);
    }

    [Fact]
    public async Task Ohne_MwSt_Saetze_wird_trotzdem_gerechnet_und_der_Code_gemeldet()
    {
        var position = await SalesAsync(100m, PositionData.VatA);

        await _world.Recalculator(vatRates: UnavailablePorts.VatRates).RecalculateAsync(_world.Offer.Id, default);

        position.TotalAmount.Should().Be(100m);
        _world.OfferTotals!.VatAmount.Should().Be(0m);
        _world.OfferTotals.VatCodesWithoutRate.Should().Equal(PositionData.VatA);
    }

    [Fact]
    public async Task Positionen_optionaler_Etappen_zaehlen_und_werden_getrennt_ausgewiesen()
    {
        var option = _world.Offer.AddStage(new OfferStageData("Option Reinigung", null, null, null, null, null, null, IsOption: true));
        await SalesAsync(100m);
        var item = _world.Catalog.Add(1, "R-1");
        _world.Prices.Price(item.ItemId, 40m);
        await _world.AddHandler().Handle(new AddOfferPositions(_world.Offer.Id.Value, option.Id.Value, PriceLineKind.Sales, [item.ItemId]), default);

        _world.OfferTotals!.TotalExclVat.Should().Be(140m);
        _world.OfferTotals.OptionTotalAmount.Should().Be(40m);
    }

    // ---- Teilnahme an Kopie und Löschen ----------------------------------------------------

    [Fact]
    public async Task Kopie_der_Offerte_kopiert_die_Positionen_in_die_zugeordneten_Etappen_samt_Summen()
    {
        await SalesAsync(100m, PositionData.VatA);
        var copy = _world.Offers.Add(Offer.Create(
            new OfferData { OfferDate = new DateOnly(2026, 11, 25), DepartmentId = _world.Offer.DepartmentId },
            "3002026-1002",
            OfferId.New()));
        var stageMap = copy.CopyStagesFrom(_world.Offer);

        await _world.Participant().OfferCopiedAsync(new OfferCopyContext(_world.Offer.Id, copy.Id, stageMap, OfferCopyMode.Manual), default);

        var copied = _world.Positions.All.Where(position => position.OfferId == copy.Id.Value).Should().ContainSingle().Subject;
        copied.StageId.Should().Be(stageMap[_world.Stage.Id].Value);
        copied.UnitPrice.Should().Be(100m);
        var totals = _world.Totals.Of(copy.Id);
        totals.Should().NotBeNull();
        totals!.TotalExclVat.Should().Be(100m);
        totals.TotalInclVat.Should().Be(108.10m);
        _world.Positions.All.Where(position => position.OfferId == _world.Offer.Id.Value).Should().ContainSingle("die Quelle bleibt");
    }

    [Fact]
    public async Task Kopie_einer_Etappe_kopiert_ihre_Positionen_und_rechnet_neu()
    {
        await SalesAsync(100m);
        var target = _world.Offer.CopyStage(_world.Stage.Id);

        await _world.Participant().StageCopiedAsync(_world.Offer.Id, _world.Stage.Id, target.Id, default);

        _world.Positions.OfStage(target.Id.Value).Should().ContainSingle().Which.UnitPrice.Should().Be(100m);
        _world.OfferTotals!.TotalExclVat.Should().Be(200m);
    }

    [Fact]
    public async Task Geloeschte_Etappe_loescht_ihre_Positionen_und_rechnet_neu()
    {
        await SalesAsync(100m);

        await _world.Participant().StageRemovedAsync(_world.Offer.Id, _world.Stage.Id, default);

        _world.Positions.All.Should().BeEmpty();
        _world.Positions.Removed.Should().ContainSingle();
        _world.OfferTotals!.TotalExclVat.Should().Be(0m);
    }

    // ---- Leser -----------------------------------------------------------------------------

    [Fact]
    public async Task Leser_liefert_Summen_je_Etappe_und_Art_und_die_MwSt_Zeilen()
    {
        await SalesAsync(100m, PositionData.VatA);
        await SalesAsync(50m, PositionData.VatA);
        var service = _world.Catalog.Add(2, "D-1");
        _world.Prices.Price(service.ItemId, 10m);
        await _world.AddAsync(PriceLineKind.Service, service);
        var reader = new OfferPositionReader(_world.Positions, _world.Totals);

        var totals = await reader.GetStageKindTotalsAsync(_world.Offer.Id, default);
        var vatLines = await reader.GetVatLinesAsync(_world.Offer.Id, default);
        var positions = await reader.ListAsync(_world.Offer.Id, default);

        totals.Should().Equal(
            new OfferStageKindTotal(_world.Stage.Id.Value, PriceLineKind.Service, 35m, 35m),
            new OfferStageKindTotal(_world.Stage.Id.Value, PriceLineKind.Sales, 150m, 150m));
        vatLines.Should().ContainSingle().Which.Should().Be(new VatLine(PositionData.VatA, 8.1m, 150m, 12.15m));
        positions.Select(position => position.Kind).Should().Equal(PriceLineKind.Service, PriceLineKind.Sales, PriceLineKind.Sales);
    }

    [Fact]
    public async Task Summenleser_liefert_nur_Offerten_mit_Summen()
    {
        await SalesAsync(100m);
        var reader = new OfferAmountReader(_world.Totals);
        var withoutTotals = OfferId.New();

        var amounts = await reader.GetAsync([_world.Offer.Id, withoutTotals], default);

        amounts.Should().ContainSingle();
        amounts[_world.Offer.Id].TotalExclVat.Should().Be(100m);
        amounts[_world.Offer.Id].IsLegacySnapshot.Should().BeFalse();
    }
}
