using FluentAssertions;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>Befehle der Positionen (Entwurf Offerte 5.4) mit Speichern im Arbeitsspeicher.</summary>
public sealed class OfferPositionHandlerTests
{
    private readonly PositionTestWorld _world = new();

    private AddOfferPositions Add(PriceLineKind kind, params Guid[] itemIds) =>
        new(_world.Offer.Id.Value, _world.Stage.Id.Value, kind, itemIds);

    // ---- Hinzufügen ------------------------------------------------------------------------

    [Fact]
    public async Task Hinzufuegen_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var item = _world.Catalog.Add(2, "D-1");

        var result = await _world.AddHandler(PositionTestUser.Reader()).Handle(Add(PriceLineKind.Service, item.ItemId), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Positions.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Hinzufuegen_schreibt_den_Artikel_ab_bepreist_ihn_und_rechnet_die_Offerte()
    {
        var item = _world.Catalog.Add(2, "D-1", vatCodeId: PositionData.VatA);
        _world.Prices.Price(item.ItemId, 95m);

        var added = await _world.AddAsync(PriceLineKind.Service, item);

        var position = _world.Positions.All.Should().ContainSingle().Subject;
        added.PositionIds.Should().Equal(position.Id.Value);
        position.Kind.Should().Be(PriceLineKind.Service);
        position.ItemNumber.Should().Be("D-1");
        position.VatCodeId.Should().Be(PositionData.VatA);
        position.Quantity.Should().Be(1m);
        position.Period.Should().Be(3.5m, "Stunden aus 08:00 bis 11:30 der Etappe");
        position.UnitPrice.Should().Be(95m);
        position.UnitPriceForeign.Should().Be(95m);
        position.TotalAmount.Should().Be(332.50m);
        _world.Catalog.LastLanguage.Should().Be("fr", "Texte in der Sprache der Offerte");
        _world.OfferTotals!.TotalExclVat.Should().Be(332.50m);
        _world.OfferTotals.VatAmount.Should().Be(26.93m, "R2(332.50 × 8.1 %)");
        _world.VatRates.Dates.Should().OnlyContain(date => date == PositionTestWorld.OfferDate, "Stichtag ist das Offertdatum");
    }

    [Fact]
    public async Task Preisfindung_nimmt_die_Preisliste_des_Kunden_wenn_die_Offerte_keine_hat_und_faellt_auf_die_Standardliste_zurueck()
    {
        var customerList = new OfferPriceListRef(Guid.NewGuid(), null);
        _world.Prices.CustomerLists[_world.Offer.CustomerId!.Value] = customerList;
        var item = _world.Catalog.Add(1, "V-1");

        await _world.AddAsync(PriceLineKind.Sales, item);

        var request = _world.Prices.Requests.Should().ContainSingle().Subject;
        request.Date.Should().Be(PositionTestWorld.OfferDate);
        request.Quantity.Should().Be(1m);
        request.PriceList.Should().Be(customerList);
        request.FallbackPriceList.Should().Be(_world.Prices.Fallback);
    }

    [Fact]
    public async Task Preisliste_der_Offerte_geht_vor_dem_Kunden()
    {
        var offerList = Guid.NewGuid();
        _world.Offer.ChangePricing(_world.Offer.ToPricingData() with { PriceListId = offerList });
        var item = _world.Catalog.Add(1, "V-1");

        await _world.AddAsync(PriceLineKind.Sales, item);

        _world.Prices.CustomerCalls.Should().Be(0);
        _world.Prices.Requests.Single().PriceList.Should().Be(new OfferPriceListRef(offerList, null));
    }

    [Fact]
    public async Task Ohne_Preis_gilt_0_und_der_Artikel_wird_gemeldet()
    {
        var item = _world.Catalog.Add(1, "V-1");

        var added = await _world.AddAsync(PriceLineKind.Sales, item);

        added.ItemIdsWithoutPrice.Should().Equal(item.ItemId);
        _world.Positions.All.Single().UnitPrice.Should().Be(0m);
    }

    [Fact]
    public async Task Miete_mit_Lagermiete_erhaelt_die_Art_31_und_die_Periode_1()
    {
        var rent = _world.Catalog.Add(3, "M-1");
        var warehouse = _world.Catalog.Add(3, "L-1", isWarehouseRent: true);

        await _world.AddAsync(PriceLineKind.Rent, rent, warehouse);

        _world.Positions.All.Select(position => (position.ItemNumber, position.Kind, position.Period, position.SortOrder))
            .Should().Equal(("M-1", PriceLineKind.Rent, 1m, 1), ("L-1", PriceLineKind.WarehouseRent, 1m, 2));
    }

    [Fact]
    public async Task Ein_Artikel_steht_je_Etappe_und_Art_hoechstens_einmal()
    {
        var item = _world.Catalog.Add(1, "V-1");
        await _world.AddAsync(PriceLineKind.Sales, item);

        var again = await _world.AddAsync(PriceLineKind.Sales, item, item);

        again.PositionIds.Should().BeEmpty();
        again.SkippedItemIds.Should().Equal(item.ItemId);
        _world.Positions.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Mit_Fremdwaehrung_entsteht_der_Preis_in_Fremdwaehrung_mit_dem_Kurs_der_Offerte()
    {
        _world.Offer.ChangePricing(_world.Offer.ToPricingData() with { CurrencyId = PositionData.Euro, ExchangeRate = 0.9345m });
        var item = _world.Catalog.Add(1, "V-1");
        _world.Prices.Price(item.ItemId, 100m);

        await _world.AddAsync(PriceLineKind.Sales, item);

        var position = _world.Positions.All.Single();
        position.UnitPriceForeign.Should().Be(107.01m);
        position.TotalAmountForeign.Should().Be(107.01m);
        _world.OfferTotals!.TotalExclVatForeign.Should().Be(107.01m);
    }

    [Theory]
    [InlineData(1, true, false, OfferPositionRules.ItemKindMismatch)]
    [InlineData(2, false, false, OfferPositionRules.ItemInactive)]
    [InlineData(2, true, true, OfferPositionRules.HelperItem)]
    public async Task Nur_aktive_Artikel_der_Art_ohne_Hilfsartikel(int groupTypeNumber, bool isActive, bool isHelperItem, string rule)
    {
        var item = _world.Catalog.Add(groupTypeNumber, "X-1", isActive: isActive, isHelperItem: isHelperItem);

        var result = await _world.AddHandler().Handle(Add(PriceLineKind.Service, item.ItemId), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(rule);
        _world.Positions.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Uebrige_lassen_sich_nicht_hinzufuegen()
    {
        var result = await _world.AddHandler().Handle(Add(PriceLineKind.Other, Guid.NewGuid()), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(OfferPositionRules.KindNotAddable);
    }

    [Fact]
    public async Task Ein_unbekannter_Artikel_und_eine_unbekannte_Etappe_werden_als_nicht_gefunden_gemeldet()
    {
        var unknownItem = await _world.AddHandler().Handle(Add(PriceLineKind.Sales, Guid.NewGuid()), default);
        var unknownStage = await _world.AddHandler().Handle(
            new AddOfferPositions(_world.Offer.Id.Value, Guid.NewGuid(), PriceLineKind.Sales, [_world.Catalog.Add(1, "V-1").ItemId]), default);

        unknownItem.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownStage.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Eine_umgewandelte_Offerte_ist_gesperrt()
    {
        _world.Offer.MarkOrdered(PositionData.Now);
        var item = _world.Catalog.Add(1, "V-1");

        var result = await _world.AddHandler().Handle(Add(PriceLineKind.Sales, item.ItemId), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(OfferGuard.LockedRule);
    }

    [Fact]
    public async Task Ohne_Artikelkatalog_laesst_sich_nichts_hinzufuegen()
    {
        var result = await _world.AddHandler(catalog: UnavailablePorts.Catalog).Handle(Add(PriceLineKind.Sales, Guid.NewGuid()), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(UnavailablePorts.UnavailableRule("offer_item_catalog"));
    }

    [Fact]
    public async Task Ohne_Preisquelle_entsteht_die_Position_mit_Preis_0()
    {
        var item = _world.Catalog.Add(1, "V-1");
        var handler = new AddOfferPositionsHandler(
            _world.Offers, _world.Positions, _world.Catalog, UnavailablePorts.Prices, _world.Recalculator(), PositionTestUser.Editor());

        var result = await handler.Handle(Add(PriceLineKind.Sales, item.ItemId), default);

        result.Value.ItemIdsWithoutPrice.Should().Equal(item.ItemId);
        _world.Positions.All.Single().UnitPrice.Should().Be(0m);
    }

    // ---- Ändern ----------------------------------------------------------------------------

    private async Task<OfferPosition> SalesPositionAsync(decimal price = 100m)
    {
        var item = _world.Catalog.Add(1, "V-" + _world.Positions.All.Count);
        _world.Prices.Price(item.ItemId, price);
        await _world.AddAsync(PriceLineKind.Sales, item);
        return _world.Positions.All[^1];
    }

    private UpdateOfferPosition Update(OfferPosition position, decimal quantity, decimal unitPrice, decimal? unitPriceForeign = null, decimal discount = 0m, uint? version = null) =>
        new(_world.Offer.Id.Value, position.Id.Value, version ?? position.Version, new OfferPositionInput(quantity, position.Period, unitPrice, unitPriceForeign, discount));

    [Fact]
    public async Task Aendern_rechnet_Zeile_und_Summen_neu()
    {
        var position = await SalesPositionAsync();

        var result = await _world.UpdateHandler().Handle(Update(position, 3m, 100m, discount: 10m), default);

        result.IsSuccess.Should().BeTrue();
        position.Quantity.Should().Be(3m);
        position.TotalAmount.Should().Be(270.00m);
        _world.OfferTotals!.TotalExclVat.Should().Be(270.00m);
    }

    [Fact]
    public async Task Aendern_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var position = await SalesPositionAsync();

        var result = await _world.UpdateHandler().Handle(Update(position, 3m, 100m, version: position.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        position.Quantity.Should().Be(1m);
    }

    [Fact]
    public async Task Ein_Preis_in_Fremdwaehrung_bestimmt_den_Preis()
    {
        _world.Offer.ChangePricing(_world.Offer.ToPricingData() with { CurrencyId = PositionData.Euro, ExchangeRate = 0.9345m });
        var position = await SalesPositionAsync();

        await _world.UpdateHandler().Handle(Update(position, 1m, position.UnitPrice, unitPriceForeign: 200m), default);

        position.UnitPriceForeign.Should().Be(200m);
        position.UnitPrice.Should().Be(186.90m, "R2(200 × 0.9345)");
    }

    [Fact]
    public async Task Bleibt_der_Preis_bleibt_auch_der_Preis_in_Fremdwaehrung()
    {
        _world.Offer.ChangePricing(_world.Offer.ToPricingData() with { CurrencyId = PositionData.Euro, ExchangeRate = 0.9345m });
        var position = await SalesPositionAsync();
        await _world.UpdateHandler().Handle(Update(position, 1m, position.UnitPrice, unitPriceForeign: 107m), default);

        await _world.UpdateHandler().Handle(Update(position, 2m, position.UnitPrice), default);

        position.UnitPriceForeign.Should().Be(107m);
        position.Quantity.Should().Be(2m);
    }

    [Fact]
    public async Task Eine_Position_einer_anderen_Offerte_wird_nicht_gefunden()
    {
        var other = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 10m);
        await _world.Positions.AddAsync(other);

        var result = await _world.UpdateHandler().Handle(Update(other, 2m, 10m), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ungueltige_Eingaben_lehnt_der_Validator_ab()
    {
        var validator = new UpdateOfferPositionValidator();

        var result = await validator.ValidateAsync(new UpdateOfferPosition(
            Guid.NewGuid(), Guid.NewGuid(), 0, new OfferPositionInput(1.005m, 0m, 10m, null, 120m)));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.Quantity", "Data.DiscountPercent");
    }

    // ---- Löschen ---------------------------------------------------------------------------

    [Fact]
    public async Task Loeschen_rechnet_die_Offerte_ohne_die_Position()
    {
        var first = await SalesPositionAsync(100m);
        await SalesPositionAsync(50m);

        var result = await _world.RemoveHandler().Handle(new RemoveOfferPosition(_world.Offer.Id.Value, first.Id.Value, first.Version), default);

        result.IsSuccess.Should().BeTrue();
        _world.Positions.Removed.Should().ContainSingle().Which.Should().BeSameAs(first);
        _world.OfferTotals!.TotalExclVat.Should().Be(50m);
    }

    // ---- Rabatt einer Art ------------------------------------------------------------------

    [Fact]
    public async Task Rabatt_der_Leiste_gilt_fuer_Miete_und_Lagermiete_der_Etappe()
    {
        var rent = _world.Catalog.Add(3, "M-1");
        var warehouse = _world.Catalog.Add(3, "L-1", isWarehouseRent: true);
        var sales = _world.Catalog.Add(1, "V-1");
        _world.Prices.Price(rent.ItemId, 100m);
        _world.Prices.Price(warehouse.ItemId, 100m);
        await _world.AddAsync(PriceLineKind.Rent, rent, warehouse);
        await _world.AddAsync(PriceLineKind.Sales, sales);

        var result = await _world.DiscountHandler().Handle(
            new SetOfferPositionsDiscount(_world.Offer.Id.Value, _world.Stage.Id.Value, PriceLineKind.Rent, 15m), default);

        result.Value.Should().Be(2);
        _world.Positions.All.Select(position => position.DiscountPercent).Should().Equal(15m, 15m, 0m);
        _world.OfferTotals!.TotalExclVat.Should().Be(170.00m);
    }

    [Fact]
    public async Task Gebuehren_haben_keinen_Rabatt_der_Leiste()
    {
        var result = await _world.DiscountHandler().Handle(
            new SetOfferPositionsDiscount(_world.Offer.Id.Value, _world.Stage.Id.Value, PriceLineKind.Fee, 5m), default);

        UnavailablePorts.RuleOf(result.Errors).Should().Be(OfferPositionRules.FeeWithoutDiscount);
    }

    [Fact]
    public async Task Bei_Gesamtrabatt_bleibt_der_Rabatt_der_Leiste_ohne_Wirkung()
    {
        _world.Offer.ChangePricing(_world.Offer.ToPricingData() with { DiscountPercent = 5m });
        var position = await SalesPositionAsync();

        await _world.DiscountHandler().Handle(
            new SetOfferPositionsDiscount(_world.Offer.Id.Value, _world.Stage.Id.Value, PriceLineKind.Sales, 20m), default);

        position.DiscountPercent.Should().Be(5m);
        position.TotalAmount.Should().Be(95m);
    }

    // ---- Abfragen --------------------------------------------------------------------------

    [Fact]
    public async Task Positionen_einer_Etappe_in_der_Reihenfolge_der_Anzeige()
    {
        var sales = _world.Catalog.Add(1, "V-1");
        var service = _world.Catalog.Add(2, "D-1");
        await _world.AddAsync(PriceLineKind.Sales, sales);
        await _world.AddAsync(PriceLineKind.Service, service);
        await _world.Positions.AddAsync(PositionData.Position(PriceLineKind.Sales, 1m, 0m, 1m, stageId: Guid.NewGuid()));
        var handler = new ListOfferPositionsHandler(_world.Offers, _world.Positions, PositionTestUser.Reader());

        var result = await handler.Handle(new ListOfferPositions(_world.Offer.Id.Value, _world.Stage.Id.Value), default);

        result.Value.Select(position => position.ItemNumber).Should().Equal("D-1", "V-1");
    }

    [Fact]
    public async Task Positionen_lesen_verlangt_das_Leserecht()
    {
        var handler = new ListOfferPositionsHandler(_world.Offers, _world.Positions, PositionTestUser.SignedInOnly());

        var result = await handler.Handle(new ListOfferPositions(_world.Offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Summen_einer_Offerte_ohne_Positionen_sind_0()
    {
        var handler = new GetOfferAmountsHandler(_world.Offers, _world.Totals, _world.Catalog, _world.Currencies, PositionTestUser.Reader());

        var result = await handler.Handle(new GetOfferAmounts(_world.Offer.Id.Value), default);

        result.Value.TotalExclVat.Should().Be(0m);
        result.Value.VatLines.Should().BeEmpty();
        result.Value.Warnings.Should().BeEmpty();
        result.Value.DepartmentId.Should().Be(_world.Offer.DepartmentId);
        result.Value.ItemsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Summen_mit_MwSt_und_Meldungen()
    {
        var withRate = _world.Catalog.Add(1, "V-1", vatCodeId: PositionData.VatA);
        var withoutCode = _world.Catalog.Add(1, "V-2");
        _world.Prices.Price(withRate.ItemId, 100m);
        _world.Prices.Price(withoutCode.ItemId, 10m);
        await _world.AddAsync(PriceLineKind.Sales, withRate, withoutCode);
        var handler = new GetOfferAmountsHandler(_world.Offers, _world.Totals, UnavailablePorts.Catalog, _world.Currencies, PositionTestUser.Reader());

        var result = await handler.Handle(new GetOfferAmounts(_world.Offer.Id.Value), default);

        result.Value.TotalExclVat.Should().Be(110m);
        result.Value.VatAmount.Should().Be(8.10m);
        result.Value.TotalInclVat.Should().Be(118.10m);
        result.Value.VatLines.Should().ContainSingle().Which.Should().Be(new VatLine(PositionData.VatA, 8.1m, 100m, 8.10m));
        result.Value.LinesWithoutVatCode.Should().Be(1);
        result.Value.Warnings.Should().ContainSingle().Which.Should().Contain("keinen MwSt.-Code");
        result.Value.ItemsAvailable.Should().BeFalse();
    }
}
