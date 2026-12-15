using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Items;

/// <summary>
/// Geräte-Methoden des Katalogs (Teil 3 6.1), Bilder über den Kundenartikel der Route, Wechsel des Lagerkunden und
/// Eingabeprüfung der Kundenartikel (Paket WS, Nachbesserung).
/// </summary>
public sealed class WmsItemDeviceAndPictureTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    private readonly IWmsItemRepository _items = Substitute.For<IWmsItemRepository>();
    private readonly IWmsItemReadStore _store = Substitute.For<IWmsItemReadStore>();
    private readonly IWmsClientReadStore _clients = Substitute.For<IWmsClientReadStore>();
    private readonly IWmsFileStore _files = Substitute.For<IWmsFileStore>();
    private readonly WmsClient _client = Client();
    private readonly WmsClient _otherClient = Client(number: 4800);

    public WmsItemDeviceAndPictureTests()
    {
        _clients.FindAsync(_client.Id.Value, Arg.Any<CancellationToken>()).Returns(_client);
        _clients.FindAsync(_otherClient.Id.Value, Arg.Any<CancellationToken>()).Returns(_otherClient);
        _store.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(WmsItemMasterDataSet.Empty);
        _store.PicturesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, IReadOnlyList<WmsItemPicture>>());
    }

    private WmsItemCatalog Catalog() => new(_items, _store, _clients, _files, WmsSettings.Default);

    private static WmsItemInput Input(string number = "A-1", Guid? groupId = null) =>
        new(number, "N1", new WmsTexts("Stuhl", "Chair", "Chaise"), new WmsTexts("Holz", string.Empty, string.Empty), groupId, null, null,
            0.5m, 40m, 0m, 90m, 7m, "braun", "Holz", string.Empty, 1, false, false, false, 4m, 0m, 0m);

    private WmsItem Item(WmsClient? client = null, string number = "A-1", Guid? groupId = null)
    {
        var item = WmsItem.Create(WmsItemId.New(), WmsItemMapping.Data((client ?? _client).Id, Input(number, groupId), null));
        _items.GetAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        _store.ListByIdsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(item.Id.Value)), Arg.Any<CancellationToken>()).Returns([item]);
        return item;
    }

    private WmsItemPicture Picture(WmsItem item, int sortOrder = 1)
    {
        var picture = WmsItemPicture.Create(WmsItemPictureId.New(), item.Id, WmsFileId.New(), "bild.png", "image/png", string.Empty, 1, sortOrder);
        _store.FindPictureAsync(picture.Id.Value, Arg.Any<CancellationToken>()).Returns(picture);
        _items.GetPictureAsync(picture.Id, Arg.Any<CancellationToken>()).Returns(picture);
        _files.GetAsync(picture.FileId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<(byte[] Content, string ContentType)?>((Png, "image/png")));
        return picture;
    }

    [Fact]
    public async Task Picture_content_needs_the_item_of_the_route()
    {
        // Nachprüfung: items/{id}/pictures/{pictureId}/content las das Bild ohne {id}.
        var own = Item();
        var other = Item(number: "B-1");
        var picture = Picture(own);
        var handler = new GetWmsItemPictureContentHandler(Catalog(), User(WmsPermissions.ItemsView));

        var found = await handler.Handle(new GetWmsItemPictureContent(own.Id.Value, picture.Id.Value), default);
        var wrongItem = await handler.Handle(new GetWmsItemPictureContent(other.Id.Value, picture.Id.Value), default);

        found.IsSuccess.Should().BeTrue();
        found.Value.ContentType.Should().Be("image/png");
        found.Value.Content.Should().Equal(Png);
        wrongItem.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Picture_delete_needs_the_item_of_the_route()
    {
        // Nachprüfung: DELETE items/A/pictures/<Bild von B> löschte das Bild von B.
        var own = Item();
        var other = Item(number: "B-1");
        var picture = Picture(own);
        var handler = new DeleteWmsItemPictureHandler(Catalog(), _store, User(WmsPermissions.ItemsEdit));

        var wrongItem = await handler.Handle(new DeleteWmsItemPicture(other.Id.Value, picture.Id.Value), default);
        var unknownItem = await handler.Handle(new DeleteWmsItemPicture(Guid.Parse("7a000000-0000-4000-8000-0000000000fa"), picture.Id.Value), default);
        _items.DidNotReceive().RemovePicture(Arg.Any<WmsItemPicture>());
        var removed = await handler.Handle(new DeleteWmsItemPicture(own.Id.Value, picture.Id.Value), default);

        wrongItem.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownItem.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        removed.IsSuccess.Should().BeTrue();
        _items.Received(1).RemovePicture(picture);
    }

    [Fact]
    public async Task Desk_save_names_the_fixed_client_instead_of_not_found()
    {
        // Kern WR-10 (Lagerkunde fest) gegen Teil 2 WR-M10: Abweichung im Register; die Maske meldet den Grund.
        var item = Item(_otherClient);
        var handler = new SaveWmsItemHandler(Catalog(), _store, User(WmsPermissions.ItemsEdit));

        var moved = await handler.Handle(new SaveWmsItem(_client.Id.Value, item.Id.Value, item.Version, Input()), default);
        var same = await handler.Handle(new SaveWmsItem(_otherClient.Id.Value, item.Id.Value, item.Version, Input() with { Color = "rot" }), default);

        RuleOf(moved).Should().Be(WmsItemRuleNames.ClientChangeNotAllowed);
        item.ClientId.Should().Be(_otherClient.Id);
        same.IsSuccess.Should().BeTrue();
        item.Color.Should().Be("rot");
    }

    [Fact]
    public async Task Device_group_options_use_the_language_and_the_device_limit()
    {
        var group = WmsItemGroup.Create(WmsItemGroupId.New(), _client.Id, new WmsItemGroupData("1", "Möbel", null, 1, false, true, 0));
        _store.ListGroupsAsync(_client.Id.Value, null, WmsItemLimits.MaxDeviceOptions, Arg.Any<CancellationToken>()).Returns([group]);

        var options = await Catalog().ListGroupOptionsAsync(_client.Id.Value, "fr", default);

        options.Should().Equal(new WmsGroupOption(group.Id.Value, "Möbel"));
    }

    [Fact]
    public async Task Device_items_of_a_group_are_active_items_of_the_groups_client()
    {
        var group = WmsItemGroup.Create(WmsItemGroupId.New(), _client.Id, new WmsItemGroupData("1", "Möbel", null, 1, false, true, 0));
        _store.MasterDataAsync(
                Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(group.Id.Value)),
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<CancellationToken>())
            .Returns(new WmsItemMasterDataSet(
                new Dictionary<Guid, WmsItemGroup> { [group.Id.Value] = group },
                new Dictionary<Guid, WmsItemCategory>(),
                new Dictionary<Guid, WmsManufacturer>()));
        var chair = Item(groupId: group.Id.Value);
        _store.SearchAsync(Arg.Any<WmsItemQuery>(), 0, WmsItemLimits.MaxDeviceOptions, Arg.Any<CancellationToken>())
            .Returns(new WmsItemIdPage([chair.Id.Value], 1));

        var options = await Catalog().ListItemsAsync(group.Id.Value, "stu", "fr", default);
        var unknown = await Catalog().ListItemsAsync(Guid.Parse("7a000000-0000-4000-8000-0000000000fb"), null, "de", default);

        options.Should().Equal(new WmsItemOption(chair.Id.Value, group.Id.Value, "A-1", "Chaise", false));
        unknown.Should().BeEmpty();
        await _store.Received(1).SearchAsync(
            Arg.Is<WmsItemQuery>(query => query.ClientId == _client.Id.Value && query.GroupId == group.Id.Value && query.OnlyActive && query.Search == "stu"),
            0, WmsItemLimits.MaxDeviceOptions, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Device_item_number_must_match_exactly()
    {
        // WR-11: Suche über den Anfang, Treffer nur bei gleicher Nummer (ohne Gross/Klein).
        var exact = Item(number: "A-1");
        var longer = Item(number: "A-10");
        _store.SearchAsync(Arg.Any<WmsItemQuery>(), 0, WmsItemLimits.MaxDeviceOptions, Arg.Any<CancellationToken>())
            .Returns(new WmsItemIdPage([exact.Id.Value, longer.Id.Value], 2));
        _store.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([exact, longer]);

        var found = await Catalog().FindByItemNumberAsync(_client.Id.Value, " a-1 ", "de", default);
        var empty = await Catalog().FindByItemNumberAsync(_client.Id.Value, "  ", "de", default);

        found.Should().ContainSingle().Which.Id.Should().Be(exact.Id.Value);
        empty.Should().BeEmpty();
        await _store.Received(1).SearchAsync(
            Arg.Is<WmsItemQuery>(query => query.NumberPrefix == "a-1" && query.ClientId == _client.Id.Value && query.OnlyActive),
            0, WmsItemLimits.MaxDeviceOptions, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Device_item_card_shows_client_dimensions_and_picture()
    {
        var item = Item();
        var picture = Picture(item);
        _store.ClientNameAsync(_client.Id.Value, Arg.Any<CancellationToken>()).Returns("Muster Lager");
        _store.PicturesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<WmsItemPicture>> { [item.Id.Value] = [picture] });

        var card = await Catalog().GetItemCardAsync(item.Id.Value, "en", default);
        var missing = await Catalog().GetItemCardAsync(Guid.Parse("7a000000-0000-4000-8000-0000000000fc"), "de", default);

        card.Should().NotBeNull();
        card!.Name.Should().Be("Chair");
        card.ClientName.Should().Be("Muster Lager");
        card.Length.Should().BeNull("Länge 0 heisst nicht erfasst");
        card.Width.Should().Be(40m);
        card.Height.Should().Be(90m);
        card.HasPicture.Should().BeTrue();
        missing.Should().BeNull();
    }

    [Fact]
    public async Task Device_first_picture_is_the_first_by_order()
    {
        var item = Item();
        var first = Picture(item, sortOrder: 1);
        var second = Picture(item, sortOrder: 2);
        _files.GetAsync(second.FileId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<(byte[] Content, string ContentType)?>(([1, 2, 3], "image/gif")));
        _store.PicturesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<WmsItemPicture>> { [item.Id.Value] = [first, second] });

        var picture = await Catalog().OpenFirstPictureAsync(item.Id.Value, default);
        var none = await Catalog().OpenFirstPictureAsync(Guid.Parse("7a000000-0000-4000-8000-0000000000fd"), default);

        picture.Should().NotBeNull();
        picture!.ContentType.Should().Be("image/png");
        using var reader = new MemoryStream();
        await picture.Content.CopyToAsync(reader);
        reader.ToArray().Should().Equal(Png);
        none.Should().BeNull();
    }

    [Fact]
    public void Item_inputs_are_checked_for_required_fields_and_limits()
    {
        var validator = new SaveWmsItemValidator();
        var valid = new SaveWmsItem(_client.Id.Value, null, null, Input());
        var broken = new SaveWmsItem(Guid.Empty, Guid.Parse("7a000000-0000-4000-8000-0000000000c9"), null, Input(number: string.Empty) with
        {
            Name = new WmsTexts(string.Empty, string.Empty, string.Empty),
            MinQuantity = 5m,
            MaxQuantity = 2m,
            Weight = -1m,
            Color = new string('c', WmsValues.ShortTextMaxLength + 1),
        });

        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        var result = validator.TestValidate(broken);
        result.ShouldHaveValidationErrorFor(command => command.ClientId);
        result.ShouldHaveValidationErrorFor(command => command.ExpectedVersion);
        result.ShouldHaveValidationErrorFor(command => command.Input.Number);
        result.ShouldHaveValidationErrorFor(command => command.Input.Name.De);
        result.ShouldHaveValidationErrorFor(command => command.Input.MaxQuantity);
        result.ShouldHaveValidationErrorFor(command => command.Input);
        new GetWmsItemPictureContentValidator().TestValidate(new GetWmsItemPictureContent(Guid.Empty, Guid.Empty))
            .ShouldHaveValidationErrorFor(query => query.ItemId);
        new DeleteWmsItemPictureValidator().TestValidate(new DeleteWmsItemPicture(_client.Id.Value, Guid.Empty))
            .ShouldHaveValidationErrorFor(command => command.PictureId);
        new SearchWmsItemsValidator().TestValidate(new SearchWmsItems(_client.Id.Value, new string('s', WmsItemLimits.MaxSearchLength + 1), null, null, null, false, 1, 50))
            .ShouldHaveValidationErrorFor(query => query.Search);
        new UploadWmsItemPictureValidator().TestValidate(new UploadWmsItemPicture(Guid.Empty, "a.png", "image/png", string.Empty, []))
            .ShouldHaveValidationErrorFor(command => command.Content);
    }
}
