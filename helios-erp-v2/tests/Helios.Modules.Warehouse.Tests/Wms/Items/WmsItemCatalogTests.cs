using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Items;

/// <summary>Kundenartikel, Bilder, Gruppen, Kategorien und Hersteller (WR-10 bis WR-16, WR-62; Paket WS).</summary>
public sealed class WmsItemCatalogTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    private readonly IWmsItemRepository _items = Substitute.For<IWmsItemRepository>();
    private readonly IWmsItemReadStore _store = Substitute.For<IWmsItemReadStore>();
    private readonly IWmsClientReadStore _clients = Substitute.For<IWmsClientReadStore>();
    private readonly IWmsFileStore _files = Substitute.For<IWmsFileStore>();
    private readonly WmsClient _client = Client();
    private readonly WmsClient _otherClient = Client(number: 4800);

    public WmsItemCatalogTests()
    {
        _clients.FindAsync(_client.Id.Value, Arg.Any<CancellationToken>()).Returns(_client);
        _clients.FindAsync(_otherClient.Id.Value, Arg.Any<CancellationToken>()).Returns(_otherClient);
        _store.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(WmsItemMasterDataSet.Empty);
        _items.ListPicturesAsync(Arg.Any<WmsItemId>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private WmsItemCatalog Catalog(int maxPictureBytes = 1024) =>
        new(_items, _store, _clients, _files, WmsSettings.Default with { MaxPictureBytes = maxPictureBytes });

    private static WmsItemInput Input(string number = "A-1", bool serials = false, Guid? groupId = null) =>
        new(number, "N1", new WmsTexts("Stuhl", "Chair", "Chaise"), new WmsTexts("Holz", string.Empty, string.Empty), groupId, null, null,
            0.5m, 40m, 45m, 90m, 7m, "braun", "Holz", string.Empty, 1, false, false, serials, 4m, 0m, 0m);

    private WmsItem Item(WmsClient? client = null, string number = "A-1", bool serials = false)
    {
        var item = WmsItem.Create(WmsItemId.New(), WmsItemMapping.Data((client ?? _client).Id, Input(number, serials), null));
        _items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        _store.ListByIdsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(item.Id.Value)), Arg.Any<CancellationToken>()).Returns([item]);
        return item;
    }

    [Fact]
    public async Task Save_rejects_group_of_another_client()
    {
        // WR-10: Gruppe, Kategorie und Hersteller desselben Lagerkunden.
        var group = WmsItemGroup.Create(WmsItemGroupId.New(), _otherClient.Id, new WmsItemGroupData("1", "Möbel", null, 1, false, true, 0));
        _store.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new WmsItemMasterDataSet(
                new Dictionary<Guid, WmsItemGroup> { [group.Id.Value] = group },
                new Dictionary<Guid, WmsItemCategory>(),
                new Dictionary<Guid, WmsManufacturer>()));

        var result = await Catalog().SaveAsync(_client.Id.Value, null, null, Input(groupId: group.Id.Value), default);

        RuleOf(result).Should().Be(WmsRuleNames.ItemWrongClient);
        _items.DidNotReceive().Add(Arg.Any<WmsItem>());
    }

    [Fact]
    public async Task Save_rejects_number_of_the_same_client()
    {
        _items.NumberExistsAsync(_client.Id, "A-1", null, Arg.Any<CancellationToken>()).Returns(true);

        var result = await Catalog().SaveAsync(_client.Id.Value, null, null, Input(), default);

        RuleOf(result).Should().Be(WmsRuleNames.ItemNumberExists);
    }

    [Fact]
    public async Task Save_of_item_of_another_client_is_not_found_and_stale_version_is_a_conflict()
    {
        // Teil 4 WR-P24: fremde Kundenartikel bleiben unsichtbar.
        var foreign = Item(_otherClient);
        var own = Item();

        var hidden = await Catalog().SaveAsync(_client.Id.Value, foreign.Id.Value, foreign.Version, Input(), default);
        var stale = await Catalog().SaveAsync(_client.Id.Value, own.Id.Value, own.Version + 1, Input(), default);

        hidden.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Serial_flag_is_locked_by_serials_or_stock()
    {
        // WR-13: das Original lässt das Kennzeichen jederzeit ändern (Berichtigung).
        var item = Item();
        _store.HasSerialsOrStockAsync(item.Id.Value, Arg.Any<CancellationToken>()).Returns(true);

        var result = await Catalog().SaveAsync(_client.Id.Value, item.Id.Value, item.Version, Input(serials: true), default);

        RuleOf(result).Should().Be(WmsRuleNames.ItemSerialFlagLocked);
        item.HasSerialNumbers.Should().BeFalse();
    }

    [Fact]
    public async Task Portal_input_keeps_fields_it_does_not_know()
    {
        var item = Item();
        var full = Input() with { Number2 = "N2", Price = 12.5m, IsWarehouseBox = true, IsActive = false, Name = new WmsTexts("Stuhl", "Chair", "Chaise", "Sedia") };
        (await Catalog().SaveAsync(_client.Id.Value, item.Id.Value, item.Version, full, default)).IsSuccess.Should().BeTrue();

        var portal = Input() with { Name = new WmsTexts("Stuhl neu", "Chair new", "Chaise neuve") };
        var result = await Catalog().SaveAsync(_client.Id.Value, item.Id.Value, item.Version, portal, default);

        result.IsSuccess.Should().BeTrue();
        item.Name.Should().Be("Stuhl neu");
        item.Number2.Should().Be("N2");
        item.Price.Should().Be(12.5m);
        item.IsWarehouseBox.Should().BeTrue();
        item.IsActive.Should().BeFalse();
        WmsItemTexts.Read(item.Name, item.TranslationsJson, WmsItemTexts.NameField).Should().Be(new WmsTexts("Stuhl neu", "Chair new", "Chaise neuve", "Sedia"));
    }

    [Fact]
    public async Task Delete_is_blocked_by_stock_and_by_stored_serials()
    {
        // WR-14: das Original löscht ohne Prüfung (Berichtigung).
        var item = Item();
        _store.HasStockAsync(item.Id.Value, Arg.Any<CancellationToken>()).Returns(true);
        var withStock = await Catalog().DeleteAsync(item.Id.Value, item.Version, default);
        _store.HasStockAsync(item.Id.Value, Arg.Any<CancellationToken>()).Returns(false);
        _store.HasStoredSerialsAsync(item.Id.Value, Arg.Any<CancellationToken>()).Returns(true);
        var withSerials = await Catalog().DeleteAsync(item.Id.Value, item.Version, default);
        _store.HasStoredSerialsAsync(item.Id.Value, Arg.Any<CancellationToken>()).Returns(false);
        var deleted = await Catalog().DeleteAsync(item.Id.Value, item.Version, default);

        RuleOf(withStock).Should().Be(WmsRuleNames.ItemNotDeletable);
        RuleOf(withSerials).Should().Be(WmsRuleNames.ItemNotDeletable);
        deleted.IsSuccess.Should().BeTrue();
        _items.Received(1).Remove(item);
    }

    [Fact]
    public async Task Picture_type_comes_from_the_content()
    {
        // WR-16: die angegebene Art zählt nicht; ein als PNG ausgegebener Text wird abgewiesen.
        var item = Item();
        var fileId = WmsFileId.New();
        _files.PutAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(fileId);

        var text = await Catalog().AddPictureAsync(_client.Id.Value, item.Id.Value,
            new WmsPictureUpload("bild.png", "image/png", string.Empty, "<svg onload=x>"u8.ToArray()), default);
        var png = await Catalog().AddPictureAsync(_client.Id.Value, item.Id.Value,
            new WmsPictureUpload("C:\\temp\\bild.svg", "image/svg+xml", "Vorne", Png), default);
        var large = await Catalog(maxPictureBytes: 4).AddPictureAsync(_client.Id.Value, item.Id.Value,
            new WmsPictureUpload("bild.png", "image/png", string.Empty, Png), default);

        RuleOf(text).Should().Be(WmsRuleNames.PictureTypeNotAllowed);
        png.IsSuccess.Should().BeTrue();
        await _files.Received(1).PutAsync(Png, "image/png", Arg.Any<CancellationToken>());
        _items.Received(1).AddPicture(Arg.Is<WmsItemPicture>(picture =>
            picture.ContentType == "image/png" && picture.FileName == "bild.svg" && picture.FileId == fileId && picture.SortOrder == 1));
        RuleOf(large).Should().Be(WmsRuleNames.PictureTooLarge);
    }

    [Fact]
    public async Task Picture_of_another_clients_item_is_not_found()
    {
        var item = Item(_otherClient);

        var result = await Catalog().AddPictureAsync(_client.Id.Value, item.Id.Value, new WmsPictureUpload("a.png", "image/png", string.Empty, Png), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await _files.DidNotReceive().PutAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Group_name_is_unique_per_client_and_type()
    {
        // WR-15.
        _store.GroupNameInUseAsync(_client.Id.Value, 1, "Möbel", null, Arg.Any<CancellationToken>()).Returns(true);

        var result = await Catalog().SaveGroupAsync(_client.Id.Value, null, new WmsNamedEntryInput("1", 0, new WmsTexts("Möbel", string.Empty, string.Empty)), default);

        RuleOf(result).Should().Be(WmsRuleNames.GroupNameExists);
    }

    [Fact]
    public async Task Category_with_prices_and_manufacturer_in_use_are_not_deletable()
    {
        var category = WmsItemCategory.Create(WmsItemCategoryId.New(), _client.Id, new WmsItemCategoryData("1", "Stuhl", null));
        _items.GetCategoryAsync(category.Id, Arg.Any<CancellationToken>()).Returns(category);
        _store.CategoryHasPricesAsync(_client.Id.Value, category.Id.Value, Arg.Any<CancellationToken>()).Returns(true);
        var manufacturer = WmsManufacturer.Create(WmsManufacturerId.New(), _client.Id,
            new WmsManufacturerData("Muster Möbel", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null, string.Empty, string.Empty, string.Empty, string.Empty));
        _items.GetManufacturerAsync(manufacturer.Id, Arg.Any<CancellationToken>()).Returns(manufacturer);
        _store.IsReferencedAsync(_client.Id.Value, WmsMasterDataKind.Manufacturer, manufacturer.Id.Value, Arg.Any<CancellationToken>()).Returns(true);

        var categoryResult = await Catalog().DeleteCategoryAsync(_client.Id.Value, category.Id.Value, default);
        var manufacturerResult = await Catalog().DeleteManufacturerAsync(_client.Id.Value, manufacturer.Id.Value, default);
        var foreign = await Catalog().DeleteCategoryAsync(_otherClient.Id.Value, category.Id.Value, default);

        RuleOf(categoryResult).Should().Be(WmsRuleNames.CategoryNotDeletable);
        RuleOf(manufacturerResult).Should().Be(WmsItemRuleNames.ManufacturerInUse);
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _items.DidNotReceive().RemoveCategory(Arg.Any<WmsItemCategory>());
    }

    [Fact]
    public async Task Search_returns_stock_reserved_and_available()
    {
        // WR-62: verfügbar = Bestand − reserviert.
        var item = Item();
        _store.SearchAsync(Arg.Any<WmsItemQuery>(), 0, 100, Arg.Any<CancellationToken>()).Returns(new WmsItemIdPage([item.Id.Value], 1));
        _store.StockAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, WmsItemStock> { [item.Id.Value] = new(10m, 3m) });
        _store.PicturesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, IReadOnlyList<WmsItemPicture>>());

        var page = await Catalog().SearchAsync(_client.Id.Value, new WmsItemFilter(null, null, null, null, null, true, false), 1, 100, WmsItemSort.Available, true, default);

        page.TotalCount.Should().Be(1);
        page.Items.Should().ContainSingle().Which.Should().Match<WmsItemView>(view => view.InStock == 10m && view.Reserved == 3m && view.Available == 7m);
        await _store.Received(1).SearchAsync(
            Arg.Is<WmsItemQuery>(query => query.ClientId == _client.Id.Value && query.Availability == WmsAvailabilityFilter.Available && query.Sort == WmsItemSort.Available && query.Descending),
            0, 100, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handlers_check_rights()
    {
        var search = await new SearchWmsItemsHandler(_store, User(WmsPermissions.ClientsView))
            .Handle(new SearchWmsItems(_client.Id.Value, null, null, null, null, false, 1, 50), default);
        var save = await new SaveWmsItemHandler(Catalog(), _store, User(WmsPermissions.ItemsView))
            .Handle(new SaveWmsItem(_client.Id.Value, null, null, Input()), default);
        var delete = await new DeleteWmsItemHandler(Catalog(), User(WmsPermissions.ItemsEdit))
            .Handle(new DeleteWmsItem(Guid.NewGuid(), 1), default);

        search.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        save.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        delete.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }
}
