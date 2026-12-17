using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices;

/// <summary>
/// Artikelliste von «Hinzufügen» (S4, Abgleich T3 P5): der Filter «nur mit Seriennummern» wirkt in der Abfrage von Teil 1
/// vor der Grenze von 500 Treffern. Erfundene Werte.
/// </summary>
public sealed class SourceChoiceItemListTests
{
    private static readonly Guid UserId = Guid.Parse("5fc30000-0000-4000-8000-000000000001");
    private static readonly Guid ClientId = Guid.Parse("5fc30000-0000-4000-8000-0000000000c1");
    private static readonly Guid GroupId = Guid.Parse("5fc30000-0000-4000-8000-0000000000d1");
    private static readonly Guid Vitrine = Guid.Parse("5fc30000-0000-4000-8000-0000000000a1");
    private static readonly Guid VitrineKlein = Guid.Parse("5fc30000-0000-4000-8000-0000000000a2");
    private static readonly Guid Schrauben = Guid.Parse("5fc30000-0000-4000-8000-0000000000a3");

    private readonly IWmsItemReadStore store = Substitute.For<IWmsItemReadStore>();

    private static ScannerTestUser User(params string[] permissions) =>
        new(UserId, permissions.Length == 0 ? [WmsScannerPermissions.View, WmsScannerPermissions.Edit] : permissions);

    private static WmsItem Item(Guid id, string number, string name, bool serials) => WmsItem.Create(WmsItemId.From(id), new WmsItemData(
        WmsClientId.From(ClientId), number, string.Empty, string.Empty, string.Empty, string.Empty, name, string.Empty, null,
        WmsItemGroupId.From(GroupId), null, null, 1, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty, string.Empty,
        false, false, false, serials, false, true));

    private void GroupIsKnown()
    {
        var group = WmsItemGroup.Create(WmsItemGroupId.From(GroupId), WmsClientId.From(ClientId), new WmsItemGroupData("1", "Vitrinen", null, 1, false, true, 0));
        store.MasterDataAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new WmsItemMasterDataSet(
                new Dictionary<Guid, WmsItemGroup> { [GroupId] = group },
                new Dictionary<Guid, WmsItemCategory>(),
                new Dictionary<Guid, WmsManufacturer>()));
    }

    [Fact]
    public async Task Only_items_with_serial_numbers_are_asked_for_before_the_limit_and_listed_by_name()
    {
        GroupIsKnown();
        WmsItemQuery? asked = null;
        store.SearchAsync(Arg.Do<WmsItemQuery>(query => asked = query), 0, WmsItemLimits.MaxDeviceOptions, Arg.Any<CancellationToken>())
            .Returns(new WmsItemIdPage([VitrineKlein, Vitrine, Schrauben], 3));
        store.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
            [Item(VitrineKlein, "A-110", "Vitrine klein", true), Item(Vitrine, "A-100", "Vitrine", true), Item(Schrauben, "A-200", "Schrauben", false)]);

        var listed = await new ListScannerItemsHandler(store, User()).Handle(new ListScannerItems(GroupId, " vit "), CancellationToken.None);

        asked.Should().NotBeNull();
        asked!.OnlySerialItems.Should().BeTrue("der Filter wirkt vor der Grenze von 500 Treffern");
        asked.ClientId.Should().Be(ClientId);
        asked.GroupId.Should().Be(GroupId);
        asked.Search.Should().Be("vit");
        asked.OnlyActive.Should().BeTrue();
        listed.Value.Should().Equal(new ScannerOptionDto(Vitrine, "A-100 Vitrine"), new ScannerOptionDto(VitrineKlein, "A-110 Vitrine klein"));
    }

    [Fact]
    public async Task Unknown_group_gives_an_empty_list_and_the_right_edit_is_needed()
    {
        store.MasterDataAsync(default!, default!, default!, default).ReturnsForAnyArgs(WmsItemMasterDataSet.Empty);

        var empty = await new ListScannerItemsHandler(store, User()).Handle(new ListScannerItems(GroupId, null), CancellationToken.None);
        var refused = await new ListScannerItemsHandler(store, User(WmsScannerPermissions.View)).Handle(new ListScannerItems(GroupId, null), CancellationToken.None);

        empty.Value.Should().BeEmpty();
        refused.Errors[0].Should().BeOfType<ForbiddenError>();
        await store.DidNotReceiveWithAnyArgs().SearchAsync(default!, default, default, default);
    }
}
