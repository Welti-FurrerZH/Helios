using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Pricing;

/// <summary>Preismodell, Preise und Schrittkosten (WR-70 bis WR-72, F-WK-28; Paket WS).</summary>
public sealed class WmsPricingTests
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

    public WmsPricingTests()
    {
        var clientId = WmsClientId.New();
        _city = WmsPriceDistance.Create(WmsPriceDistanceId.New(), clientId, "Stadt", 0m, 10m, true);
        _region = WmsPriceDistance.Create(WmsPriceDistanceId.New(), clientId, "Region", 10m, 50m, true);
        _client = WmsClient.Create(clientId, WmsClientSupport.Data(Input(distanceId: _region.Id.Value)));
        _chairs = WmsItemCategory.Create(WmsItemCategoryId.New(), clientId, new WmsItemCategoryData("1", "Stühle", null));
        _model = WmsPriceModel.Create(WmsPriceModelId.New(), clientId, "Modell");
        _packing = _model.AddStep(WmsPriceStepId.New(), WmsLineTypes.Issue, "Packen", 1);
        _model.AddStepGroup(WmsLineTypes.Issue, _packing.Id, null, string.Empty);
        _model.SetPrice(_chairs.Id, _city.Id, _packing.Id, 5m);
        _model.SetPrice(_chairs.Id, _region.Id, _packing.Id, 10m);

        _clients.FindAsync(clientId.Value, Arg.Any<CancellationToken>()).Returns(_client);
        _pricing.FindModelAsync(clientId.Value, Arg.Any<CancellationToken>()).Returns(_model);
        _pricing.ListDistancesAsync(clientId.Value, Arg.Any<CancellationToken>()).Returns([_city, _region]);
        _pricing.ListLineTypesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _models.GetByClientAsync(clientId, Arg.Any<CancellationToken>()).Returns(_model);
        _models.ListDistancesAsync(clientId, Arg.Any<CancellationToken>()).Returns([_city, _region]);
        _models.GetDistanceAsync(Arg.Any<WmsPriceDistanceId>(), Arg.Any<CancellationToken>())
            .Returns(call => new[] { _city, _region }.FirstOrDefault(distance => distance.Id == call.Arg<WmsPriceDistanceId>()));
        _items.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new WmsItemMasterDataSet(
                new Dictionary<Guid, WmsItemGroup>(),
                new Dictionary<Guid, WmsItemCategory> { [_chairs.Id.Value] = _chairs },
                new Dictionary<Guid, WmsManufacturer>()));
    }

    private WmsPriceCalculator Calculator() => new(_pricing, _clients, _items, _orders);

    private WmsItem Item(WmsClientId clientId, WmsItemCategoryId? categoryId)
    {
        var input = new WmsItemInput("A-" + Guid.NewGuid().ToString("N")[..6], string.Empty, new WmsTexts("Stuhl", string.Empty, string.Empty),
            new WmsTexts(string.Empty, string.Empty, string.Empty), null, categoryId?.Value, null, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty,
            string.Empty, 1, false, false, false, 0m, 0m, 0m);
        return WmsItem.Create(WmsItemId.New(), WmsItemMapping.Data(clientId, input, null));
    }

    private void Known(params WmsItem[] items) =>
        _items.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([.. items]);

    [Fact]
    public async Task Price_uses_the_distance_of_the_client_and_missing_price_counts_zero()
    {
        // WR-71: Distanz des Lagerkunden («Region»), nicht die erste Distanz ohne Ordnung (Original).
        var chair = Item(_client.Id, _chairs.Id);
        var loose = Item(_client.Id, null);
        Known(chair, loose);

        var result = await Calculator().CalculateAsync(_client.Id.Value, new WmsPriceRequest(
            new WmsPriceAddress("8000", "Zürich", "A"), new WmsPriceAddress("3000", "Bern", "B"),
            [new WmsPricePosition(1, chair.Id.Value, 3m, WmsLineTypes.Issue), new WmsPricePosition(2, loose.Id.Value, 1m, WmsLineTypes.Issue),
             new WmsPricePosition(3, chair.Id.Value, 1m, WmsLineTypes.Receipt)]), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new WmsPriceLine(1, chair.Id.Value, 10m, 30m),
            new WmsPriceLine(2, loose.Id.Value, 0m, 0m),
            new WmsPriceLine(3, chair.Id.Value, 0m, 0m));
    }

    [Fact]
    public async Task Price_rejects_foreign_items_and_double_positions()
    {
        var foreign = Item(WmsClientId.New(), _chairs.Id);
        Known(foreign);

        var wrongClient = await Calculator().CalculateAsync(_client.Id.Value, new WmsPriceRequest(
            new WmsPriceAddress(string.Empty, string.Empty, string.Empty), new WmsPriceAddress(string.Empty, string.Empty, string.Empty),
            [new WmsPricePosition(1, foreign.Id.Value, 1m, WmsLineTypes.Issue)]), default);
        var twice = await Calculator().CalculateAsync(_client.Id.Value, new WmsPriceRequest(
            new WmsPriceAddress(string.Empty, string.Empty, string.Empty), new WmsPriceAddress(string.Empty, string.Empty, string.Empty),
            [new WmsPricePosition(1, foreign.Id.Value, 1m, 1), new WmsPricePosition(1, foreign.Id.Value, 1m, 1)]), default);

        RuleOf(wrongClient).Should().Be(WmsRuleNames.ItemWrongClient);
        RuleOf(twice).Should().Be(WmsPricingRuleNames.PositionTwice);
    }

    [Fact]
    public async Task Step_costs_count_only_tasks_of_the_client_with_its_distance()
    {
        // F-WK-28: das Original rechnet mit Distanz 1 über die Etappen aller Lagerkunden.
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 15);
        var orderId = Guid.Parse("7a000000-0000-4000-8000-0000000000a1");
        var taskId = Guid.Parse("7a000000-0000-4000-8000-0000000000b1");
        _orders.IsAvailable.Returns(true);
        _pricing.ListOrderIdsAsync(_client.Id.Value, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([orderId]);
        _orders.ListTaskIdsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { orderId })), from, to, true, Arg.Any<CancellationToken>())
            .Returns([taskId]);
        _pricing.ListStepCostLinesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(taskId)), Arg.Any<CancellationToken>())
            .Returns([
                new WmsStepCostLine(taskId, Guid.NewGuid(), Guid.NewGuid(), _chairs.Id.Value, WmsLineTypes.Issue, 2m, 3m),
                new WmsStepCostLine(taskId, Guid.NewGuid(), Guid.NewGuid(), _chairs.Id.Value, WmsLineTypes.Issue, 4m, 0m),
            ]);

        var regional = await Calculator().StepCostsAsync(_client.Id.Value, from, to, null, default);
        var city = await Calculator().StepCostsAsync(_client.Id.Value, from, to, _city.Id.Value, default);

        regional.Value.Should().Equal(new WmsStepCost(taskId, _packing.Id.Value, "Packen", 1, WmsLineTypes.Issue, 70m));
        city.Value.Should().ContainSingle().Which.Amount.Should().Be(35m);
    }

    [Fact]
    public async Task Step_costs_need_a_short_period_and_the_order_module()
    {
        var tooLong = await Calculator().StepCostsAsync(_client.Id.Value, new DateOnly(2025, 1, 1), new DateOnly(2026, 1, 2), null, default);
        _orders.IsAvailable.Returns(false);
        var unavailable = await Calculator().StepCostsAsync(_client.Id.Value, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), null, default);

        RuleOf(tooLong).Should().Be(WmsPricingRuleNames.PeriodInvalid);
        RuleOf(unavailable).Should().Be("integration." + WmsPriceCalculator.OrderGatewayName + ".unavailable");
    }

    private SaveWmsPriceModelHandler SaveHandler() =>
        new(_models, _clients, _items, _pricing, User(WmsPermissions.PriceModelsEdit));

    private WmsPriceModelInput CurrentInput() =>
        new("Modell",
            [new WmsPriceStepInput("s1", _packing.Id.Value, WmsLineTypes.Issue, "Packen", 1)],
            [new WmsPriceStepGroupInput(WmsLineTypes.Issue, "s1", null)],
            [new WmsPriceDistanceInput("d1", _city.Id.Value, "Stadt", 0m, 10m, true), new WmsPriceDistanceInput("d2", _region.Id.Value, "Region", 10m, 50m, true)],
            [new WmsPriceEntryInput(_chairs.Id.Value, "d1", "s1", 5m), new WmsPriceEntryInput(_chairs.Id.Value, "d2", "s1", 10m)]);

    [Fact]
    public async Task Save_adds_new_step_and_distance_by_key_and_removes_missing_prices()
    {
        var input = CurrentInput() with
        {
            Steps = [.. CurrentInput().Steps, new WmsPriceStepInput("neu", null, WmsLineTypes.Receipt, "Auspacken", 2)],
            StepGroups = [.. CurrentInput().StepGroups, new WmsPriceStepGroupInput(WmsLineTypes.Receipt, "neu", null)],
            Distances = [.. CurrentInput().Distances, new WmsPriceDistanceInput("fern", null, "Fern", 50m, 200m, false)],
            Prices = [new WmsPriceEntryInput(_chairs.Id.Value, "d2", "s1", 12m), new WmsPriceEntryInput(_chairs.Id.Value, "fern", "neu", 40m)],
        };
        WmsPriceDistance? added = null;
        _models.When(models => models.AddDistance(Arg.Any<WmsPriceDistance>())).Do(call => added = call.Arg<WmsPriceDistance>());

        var result = await SaveHandler().Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        var unpacking = _model.Steps.Single(step => step.Description == "Auspacken");
        _model.StepGroups.Should().Contain(group => group.LineTypeNumber == WmsLineTypes.Receipt && group.StepId == unpacking.Id);
        _model.Prices.Select(price => (price.DistanceId, price.StepId, price.Price)).Should().BeEquivalentTo(
            [(_region.Id, _packing.Id, 12m), (added!.Id, unpacking.Id, 40m)]);
        _models.Received(1).Update(_model);
    }

    [Fact]
    public async Task Save_rejects_stale_version_foreign_category_unknown_key_and_removing_client_distance()
    {
        var stale = await SaveHandler().Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version + 1, CurrentInput()), default);
        var foreignCategory = await SaveHandler().Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version,
            CurrentInput() with { Prices = [new WmsPriceEntryInput(Guid.Parse("7a000000-0000-4000-8000-0000000000e9"), "d1", "s1", 1m)] }), default);
        var unknownKey = await SaveHandler().Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version,
            CurrentInput() with { StepGroups = [new WmsPriceStepGroupInput(WmsLineTypes.Issue, "fehlt", null)] }), default);
        var withoutRegion = await SaveHandler().Handle(new SaveWmsPriceModel(_client.Id.Value, _model.Version,
            CurrentInput() with { Distances = [CurrentInput().Distances[0]], Prices = [] }), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        RuleOf(foreignCategory).Should().Be(WmsPricingRuleNames.CategoryNotOfClient);
        RuleOf(unknownKey).Should().Be(WmsPricingRuleNames.KeyInvalid);
        RuleOf(withoutRegion).Should().Be(WmsPricingRuleNames.DistanceInUse);
        _models.DidNotReceive().RemoveDistance(Arg.Any<WmsPriceDistance>());
    }

    [Fact]
    public async Task Price_model_needs_its_right_and_calculation_only_a_login()
    {
        var chair = Item(_client.Id, _chairs.Id);
        Known(chair);

        var get = await new GetWmsPriceModelHandler(_pricing, _clients, _items, User(WmsPermissions.ItemsView))
            .Handle(new GetWmsPriceModel(_client.Id.Value), default);
        var prices = await new CalculateWmsPricesHandler(_pricing, _clients, _items, User())
            .Handle(new CalculateWmsPrices(_client.Id.Value, WmsLineTypes.Issue, [chair.Id.Value]), default);

        get.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        prices.Value.Should().Equal(new WmsItemPriceDto(chair.Id.Value, WmsLineTypes.Issue, _region.Id.Value, 10m));
    }
}
