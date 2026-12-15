using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Clients;

/// <summary>
/// Jede Route des Stammdaten-Servers prüft ihr Recht im Handler (ForbiddenError = HTTP 403 über <c>ApiController.Failure</c>):
/// ohne das Recht kein Zugriff auf Speicher oder Repositories; mit dem Recht wird die Anfrage nicht abgewiesen (Paket WS).
/// </summary>
public sealed class WmsMasterDataRightsTests
{
    private static readonly Guid Id = Guid.Parse("7a000000-0000-4000-8000-0000000000e1");
    private static readonly Guid OtherId = Guid.Parse("7a000000-0000-4000-8000-0000000000e2");

    private static readonly WmsNamedEntryInput Entry = new("1", 0, new WmsTexts("Möbel", string.Empty, string.Empty));

    private static readonly WmsManufacturerInput Maker = new(
        "Muster Möbel", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null, string.Empty, string.Empty, string.Empty);

    private static readonly WmsItemInput Item = new("A-1", string.Empty, new WmsTexts("Stuhl", string.Empty, string.Empty),
        new WmsTexts(string.Empty, string.Empty, string.Empty), null, null, null, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty,
        string.Empty, 1, false, false, false, 0m, 0m, 0m);

    private static readonly WmsPriceModelInput PriceModel = new("Modell", [], [], [], []);

    private readonly IWmsClientRepository _clients = Substitute.For<IWmsClientRepository>();
    private readonly IWmsClientReadStore _clientStore = Substitute.For<IWmsClientReadStore>();
    private readonly IWmsUserSettingRepository _settings = Substitute.For<IWmsUserSettingRepository>();
    private readonly IWmsItemRepository _items = Substitute.For<IWmsItemRepository>();
    private readonly IWmsItemReadStore _itemStore = Substitute.For<IWmsItemReadStore>();
    private readonly IWmsFileStore _files = Substitute.For<IWmsFileStore>();
    private readonly IWmsPricingStore _pricing = Substitute.For<IWmsPricingStore>();
    private readonly IWmsPriceModelRepository _models = Substitute.For<IWmsPriceModelRepository>();
    private readonly IWarehouseNames _names = Names();

    private WmsItemCatalog Catalog() => new(_items, _itemStore, _clientStore, _files, WmsSettings.Default);

    /// <summary>Name, nötiges Recht und Aufruf je Route.</summary>
    private IEnumerable<(string Route, string Permission, Func<ICurrentUser, Task<IResultBase>> Call)> Routes()
    {
        yield return ("GET clients", WmsPermissions.ClientsView, async user =>
            await new SearchWmsClientsHandler(_clientStore, _names, user).Handle(new SearchWmsClients(null, false, 1, 50), default));
        yield return ("GET clients/{id}", WmsPermissions.ClientsView, async user =>
            await new GetWmsClientHandler(_clientStore, _names, user).Handle(new GetWmsClient(Id), default));
        yield return ("POST clients", WmsPermissions.ClientsEdit, async user =>
            await new SaveWmsClientHandler(_clients, _clientStore, _names, user).Handle(new SaveWmsClient(null, null, Input()), default));
        yield return ("DELETE clients/{id}", WmsPermissions.ClientsDelete, async user =>
            await new DeleteWmsClientHandler(_clients, _clientStore, user).Handle(new DeleteWmsClient(Id, 1), default));
        yield return ("POST clients/{id}/branches", WmsPermissions.ClientsEdit, async user =>
            await new SaveWmsClientBranchHandler(_clients, user).Handle(new SaveWmsClientBranch(Id, null, 1, "ZH", "Zürich", string.Empty), default));
        yield return ("DELETE clients/{id}/branches/{branchId}", WmsPermissions.ClientsDelete, async user =>
            await new DeleteWmsClientBranchHandler(_clients, _clientStore, user).Handle(new DeleteWmsClientBranch(Id, OtherId), default));
        yield return ("PUT users/{id}/order-group", WmsPermissions.ScannerSetupEdit, async user =>
            await new SetWmsUserOrderGroupHandler(_settings, _names, user).Handle(new SetWmsUserOrderGroup(UserId, "ZH"), default));
        yield return ("GET users/order-groups", WmsPermissions.ScannerSetupView, async user =>
            await new ListWmsUserSettingsHandler(_settings, _names, user).Handle(new ListWmsUserSettings(), default));
        yield return ("GET items", WmsPermissions.ItemsView, async user =>
            await new SearchWmsItemsHandler(_itemStore, user).Handle(new SearchWmsItems(Id, null, null, null, null, false, 1, 50), default));
        yield return ("GET items/{id}", WmsPermissions.ItemsView, async user =>
            await new GetWmsItemHandler(_itemStore, user).Handle(new GetWmsItem(Id), default));
        yield return ("POST items", WmsPermissions.ItemsEdit, async user =>
            await new SaveWmsItemHandler(Catalog(), _itemStore, user).Handle(new SaveWmsItem(Id, null, null, Item), default));
        yield return ("DELETE items/{id}", WmsPermissions.ItemsDelete, async user =>
            await new DeleteWmsItemHandler(Catalog(), user).Handle(new DeleteWmsItem(Id, 1), default));
        yield return ("POST items/{id}/pictures", WmsPermissions.ItemsEdit, async user =>
            await new UploadWmsItemPictureHandler(Catalog(), _itemStore, user).Handle(new UploadWmsItemPicture(Id, "a.png", "image/png", string.Empty, [1]), default));
        yield return ("GET items/{id}/pictures/{pictureId}/content", WmsPermissions.ItemsView, async user =>
            await new GetWmsItemPictureContentHandler(Catalog(), user).Handle(new GetWmsItemPictureContent(Id, OtherId), default));
        yield return ("DELETE items/{id}/pictures/{pictureId}", WmsPermissions.ItemsEdit, async user =>
            await new DeleteWmsItemPictureHandler(Catalog(), _itemStore, user).Handle(new DeleteWmsItemPicture(Id, OtherId), default));
        yield return ("GET clients/{id}/groups", WmsPermissions.ItemGroupsView, async user =>
            await new ListWmsItemGroupsHandler(_itemStore, user).Handle(new ListWmsItemGroups(Id), default));
        yield return ("POST clients/{id}/groups", WmsPermissions.ItemGroupsEdit, async user =>
            await new SaveWmsItemGroupHandler(Catalog(), user).Handle(new SaveWmsItemGroup(Id, null, Entry), default));
        yield return ("DELETE clients/{id}/groups/{groupId}", WmsPermissions.ItemGroupsDelete, async user =>
            await new DeleteWmsItemGroupHandler(Catalog(), user).Handle(new DeleteWmsItemGroup(Id, OtherId), default));
        yield return ("GET clients/{id}/categories", WmsPermissions.ItemCategoriesView, async user =>
            await new ListWmsItemCategoriesHandler(_itemStore, user).Handle(new ListWmsItemCategories(Id), default));
        yield return ("POST clients/{id}/categories", WmsPermissions.ItemCategoriesEdit, async user =>
            await new SaveWmsItemCategoryHandler(Catalog(), user).Handle(new SaveWmsItemCategory(Id, null, Entry), default));
        yield return ("DELETE clients/{id}/categories/{categoryId}", WmsPermissions.ItemCategoriesDelete, async user =>
            await new DeleteWmsItemCategoryHandler(Catalog(), user).Handle(new DeleteWmsItemCategory(Id, OtherId), default));
        yield return ("GET clients/{id}/manufacturers", WmsPermissions.ManufacturersView, async user =>
            await new ListWmsManufacturersHandler(_itemStore, user).Handle(new ListWmsManufacturers(Id), default));
        yield return ("POST clients/{id}/manufacturers", WmsPermissions.ManufacturersEdit, async user =>
            await new SaveWmsManufacturerHandler(Catalog(), user).Handle(new SaveWmsManufacturer(Id, null, Maker), default));
        yield return ("DELETE clients/{id}/manufacturers/{manufacturerId}", WmsPermissions.ManufacturersDelete, async user =>
            await new DeleteWmsManufacturerHandler(Catalog(), user).Handle(new DeleteWmsManufacturer(Id, OtherId), default));
        yield return ("GET pricing/{clientId}", WmsPermissions.PriceModelsView, async user =>
            await new GetWmsPriceModelHandler(_pricing, _clientStore, _itemStore, user).Handle(new GetWmsPriceModel(Id), default));
        yield return ("PUT pricing/{clientId}", WmsPermissions.PriceModelsEdit, async user =>
            await new SaveWmsPriceModelHandler(_models, _clientStore, _itemStore, _pricing, user).Handle(new SaveWmsPriceModel(Id, null, PriceModel), default));
    }

    [Fact]
    public async Task Every_route_without_its_right_is_forbidden_and_touches_nothing()
    {
        var failures = new List<string>();
        foreach (var (route, _, call) in Routes())
        {
            var result = await call(User("system.nothing"));
            if (!(result.Errors.Count == 1 && result.Errors[0] is ForbiddenError))
            {
                failures.Add(route);
            }
        }

        failures.Should().BeEmpty("jede Route verlangt ihr Recht");
        _clients.ReceivedCalls().Should().BeEmpty();
        _clientStore.ReceivedCalls().Should().BeEmpty();
        _settings.ReceivedCalls().Should().BeEmpty();
        _items.ReceivedCalls().Should().BeEmpty();
        _itemStore.ReceivedCalls().Should().BeEmpty();
        _files.ReceivedCalls().Should().BeEmpty();
        _pricing.ReceivedCalls().Should().BeEmpty();
        _models.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Every_route_with_its_right_is_not_forbidden()
    {
        _clientStore.SearchAsync(Arg.Any<string?>(), Arg.Any<bool>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new WmsClientPage([], 0));
        _itemStore.SearchAsync(Arg.Any<WmsItemQuery>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new WmsItemIdPage([], 0));
        _itemStore.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(WmsItemMasterDataSet.Empty);
        _itemStore.StockAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, WmsItemStock>());
        var failures = new List<string>();
        foreach (var (route, permission, call) in Routes())
        {
            var result = await call(User(permission));
            if (result.Errors.Any(error => error is ForbiddenError or UnauthorizedError))
            {
                failures.Add(route);
            }
        }

        failures.Should().BeEmpty();
    }

    [Fact]
    public async Task Price_calculation_needs_only_a_login()
    {
        var anonymous = Substitute.For<ICurrentUser>();
        anonymous.IsAuthenticated.Returns(false);

        var result = await new CalculateWmsPricesHandler(_pricing, _clientStore, _itemStore, anonymous)
            .Handle(new CalculateWmsPrices(Id, WmsLineTypes.Issue, [OtherId]), default);
        var signedIn = await new CalculateWmsPricesHandler(_pricing, _clientStore, _itemStore, User())
            .Handle(new CalculateWmsPrices(Id, WmsLineTypes.Issue, [OtherId]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _pricing.ReceivedCalls().Should().BeEmpty("ohne Anmeldung liest die Berechnung nichts");
        signedIn.Errors.Should().NotContain(error => error is ForbiddenError || error is UnauthorizedError);
    }
}
