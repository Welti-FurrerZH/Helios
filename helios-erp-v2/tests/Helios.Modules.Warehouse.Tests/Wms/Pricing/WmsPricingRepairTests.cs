using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Pricing;

/// <summary>Preisliste des Portals, Grenze der Schrittkosten und Bezeichnung der Stufengruppen (Paket WS, Nachbesserung).</summary>
public sealed class WmsPricingRepairTests
{
    private readonly IWmsPricingStore _pricing = Substitute.For<IWmsPricingStore>();
    private readonly IWmsClientReadStore _clients = Substitute.For<IWmsClientReadStore>();
    private readonly IWmsItemReadStore _items = Substitute.For<IWmsItemReadStore>();
    private readonly IWmsOrderGateway _orders = Substitute.For<IWmsOrderGateway>();
    private readonly IWmsPriceModelRepository _models = Substitute.For<IWmsPriceModelRepository>();
    private readonly WmsClient _client;
    private readonly WmsPriceDistance _city;
    private readonly WmsPriceDistance _region;
    private readonly WmsItemCategory _chairs;
    private readonly WmsPriceModel _model;
    private readonly WmsPriceStep _packing;
    private readonly WmsPriceStep _loading;

    public WmsPricingRepairTests()
    {
        var clientId = WmsClientId.New();
        _city = WmsPriceDistance.Create(WmsPriceDistanceId.New(), clientId, "Stadt", 0m, 10m, true);
        _region = WmsPriceDistance.Create(WmsPriceDistanceId.New(), clientId, "Region", 10m, 50m, false);
        _client = WmsClient.Create(clientId, WmsClientSupport.Data(Input(distanceId: _region.Id.Value)));
        _chairs = WmsItemCategory.Create(WmsItemCategoryId.New(), clientId, new WmsItemCategoryData("1", "Stühle", null));
        _model = WmsPriceModel.Create(WmsPriceModelId.New(), clientId, "Modell");
        _loading = _model.AddStep(WmsPriceStepId.New(), WmsLineTypes.Issue, "Laden", 1);
        _packing = _model.AddStep(WmsPriceStepId.New(), WmsLineTypes.Issue, "Packen", 2);
        _model.AddStepGroup(WmsLineTypes.Issue, _packing.Id, _loading.Id, "Packen");
        _model.SetPrice(_chairs.Id, _city.Id, _packing.Id, 5m);
        _model.SetPrice(_chairs.Id, _region.Id, _packing.Id, 10m);

        _clients.FindAsync(clientId.Value, Arg.Any<CancellationToken>()).Returns(_client);
        _pricing.FindModelAsync(clientId.Value, Arg.Any<CancellationToken>()).Returns(_model);
        _pricing.ListDistancesAsync(clientId.Value, Arg.Any<CancellationToken>()).Returns([_city, _region]);
        _pricing.ListLineTypesAsync(Arg.Any<CancellationToken>())
            .Returns([WmsLineType.Create(Guid.Parse("7a000000-0000-4000-8000-000000000b01"), WmsLineTypes.Issue, "A", "Auslieferung", null, true, false)]);
        _models.GetByClientAsync(clientId, Arg.Any<CancellationToken>()).Returns(_model);
        _models.ListDistancesAsync(clientId, Arg.Any<CancellationToken>()).Returns([_city, _region]);
        _items.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new WmsItemMasterDataSet(
                new Dictionary<Guid, WmsItemGroup>(),
                new Dictionary<Guid, WmsItemCategory> { [_chairs.Id.Value] = _chairs },
                new Dictionary<Guid, WmsManufacturer>()));
    }

    private WmsPriceCalculator Calculator() => new(_pricing, _clients, _items, _orders);

    private static WmsItem Item(WmsClientId clientId, WmsItemCategoryId? categoryId)
    {
        var input = new WmsItemInput("A-" + Guid.NewGuid().ToString("N")[..6], string.Empty, new WmsTexts("Stuhl", string.Empty, string.Empty),
            new WmsTexts(string.Empty, string.Empty, string.Empty), null, categoryId?.Value, null, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty,
            string.Empty, 1, false, false, false, 0m, 0m, 0m);
        return WmsItem.Create(WmsItemId.New(), WmsItemMapping.Data(clientId, input, null));
    }

    private WmsPriceModelInput CurrentInput(string groupDescription) =>
        new("Modell",
            [new WmsPriceStepInput("s0", _loading.Id.Value, WmsLineTypes.Issue, "Laden", 1), new WmsPriceStepInput("s1", _packing.Id.Value, WmsLineTypes.Issue, "Packen", 2)],
            [new WmsPriceStepGroupInput(WmsLineTypes.Issue, "s1", groupDescription)],
            [new WmsPriceDistanceInput("d1", _city.Id.Value, "Stadt", 0m, 10m, true), new WmsPriceDistanceInput("d2", _region.Id.Value, "Region", 10m, 50m, false)],
            [new WmsPriceEntryInput(_chairs.Id.Value, "d1", "s1", 5m), new WmsPriceEntryInput(_chairs.Id.Value, "d2", "s1", 10m)]);

    [Fact]
    public async Task Item_prices_list_portal_distances_and_priced_line_types_of_own_items()
    {
        // Teil 4 B-3: nur Distanzen «im Portal zeigen», nur Auftragsarten mit Stufengruppe, nur Artikel des Lagerkunden.
        var chair = Item(_client.Id, _chairs.Id);
        var loose = Item(_client.Id, null);
        var foreign = Item(WmsClientId.New(), _chairs.Id);
        _items.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([chair, loose, foreign]);

        var prices = await Calculator().ListItemPricesAsync(_client.Id.Value, [chair.Id.Value, loose.Id.Value, foreign.Id.Value], default);
        var unknownClient = await Calculator().ListItemPricesAsync(Guid.Parse("7a000000-0000-4000-8000-0000000000f9"), [chair.Id.Value], default);

        prices.Should().Equal(
            new WmsItemPrice(chair.Id.Value, "Stadt", "Auslieferung", 5m),
            new WmsItemPrice(loose.Id.Value, "Stadt", "Auslieferung", 0m));
        unknownClient.Should().BeEmpty();
    }

    [Fact]
    public async Task Step_costs_refuse_to_cut_orders_silently()
    {
        // Nachprüfung: über der Grenze fielen Aufträge ohne Hinweis weg, die Schrittkosten waren zu tief.
        _orders.IsAvailable.Returns(true);
        var orderIds = Enumerable.Range(0, WmsPricingLimits.MaxOrders + 1).Select(_ => Guid.NewGuid()).ToList();
        _pricing.ListOrderIdsAsync(_client.Id.Value, WmsPricingLimits.MaxOrders + 1, Arg.Any<CancellationToken>()).Returns(orderIds);

        var result = await Calculator().StepCostsAsync(_client.Id.Value, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), null, default);

        RuleOf(result).Should().Be(WmsPricingRuleNames.TooManyOrders);
        await _orders.DidNotReceive().ListTaskIdsAsync(
            Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Step_costs_read_one_order_more_than_the_limit()
    {
        _orders.IsAvailable.Returns(true);
        _pricing.ListOrderIdsAsync(_client.Id.Value, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _pricing.ListStepCostLinesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await Calculator().StepCostsAsync(_client.Id.Value, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), null, default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        await _pricing.Received(1).ListOrderIdsAsync(_client.Id.Value, WmsPricingLimits.MaxOrders + 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Renaming_a_step_group_is_saved_and_keeps_its_parent_step()
    {
        // Nachprüfung: nur die Bezeichnung geändert → Erfolg gemeldet, aber nicht gespeichert.
        var handler = new SaveWmsPriceModelHandler(_models, _clients, _items, _pricing, User(WmsPermissions.PriceModelsEdit));
        var before = _model.StepGroups.Single().Id;

        var renamed = await handler.Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version, CurrentInput("Packen und Polstern")), default);
        var group = _model.StepGroups.Single();
        var afterRename = group.Id;
        var unchanged = await handler.Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version, CurrentInput(" Packen und Polstern ")), default);

        renamed.IsSuccess.Should().BeTrue();
        group.Description.Should().Be("Packen und Polstern");
        group.LineTypeNumber.Should().Be(WmsLineTypes.Issue);
        group.StepId.Should().Be(_packing.Id);
        group.ParentStepId.Should().Be(_loading.Id);
        afterRename.Should().NotBe(before);
        unchanged.IsSuccess.Should().BeTrue();
        _model.StepGroups.Should().ContainSingle().Which.Id.Should().Be(afterRename, "gleiche Bezeichnung ändert nichts");
        _model.Prices.Should().HaveCount(2);
    }
}
