using FluentAssertions;
using Helios.Modules.Item.Application.Integration.Tablet;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Tests.Items;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Item.Tests.Integration.Tablet;

/// <summary>
/// Zulieferungen an die Schnittstelle zum Tablet (Entwurf XOR 2.5, 6.2): Artikelliste wie
/// <c>usp_ITEM_GetItemListWithoutWarehouse</c> und Artikel zu alten Schlüsseln und Nummern.
/// </summary>
public sealed class TabletItemQueriesTests
{
    private readonly ItemTestGroups _groups = new();
    private readonly InMemoryItemRepository _items;
    private readonly IItemBatchReader _reader = Substitute.For<IItemBatchReader>();

    public TabletItemQueriesTests()
    {
        _items = new InMemoryItemRepository(_groups);
    }

    private static ItemTestUser Service() => new(TabletItemAccess.RunPermission);

    private async Task<ItemDefinition> SeedAsync(string number, string name, ItemGroup? group, bool isActive = true, string? number4 = null, int? legacyId = null)
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues
        {
            Name = name,
            Number = number,
            Number4 = number4,
            GroupId = group?.Id,
            UnitNumber = 3,
            IsActive = isActive,
        }, legacyId);
        await _items.AddAsync(item);
        return item;
    }

    [Fact]
    public async Task Artikelliste_nur_aktive_Verkauf_und_Miete_ohne_Hilfsartikel_und_Lagermiete_nach_Bezeichnung()
    {
        var sales = _groups.Add(1, "Verkauf");
        var rent = _groups.Add(3, "Miete");
        var storage = _groups.Add(3, "Lagermiete", isWarehouseRent: true);
        var service = _groups.Add(2, "Dienstleistung");
        await SeedAsync("100", "Karton", sales, legacyId: 11);
        await SeedAsync("200", "Decke", rent, legacyId: 12);
        await SeedAsync("300", "Lagerplatz", storage);
        await SeedAsync("400", "Umzugsarbeiter", service);
        await SeedAsync("500", "Alter Karton", sales, isActive: false);
        await SeedAsync("600", "Hilfsartikel", sales, number4: "H");

        var result = await new ListTabletItemsHandler(_items, _groups, Service()).Handle(new ListTabletItems(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(item => item.Name).Should().Equal("Decke", "Karton");
        result.Value[1].Should().Match<TabletItemDto>(item =>
            item.LegacyId == 11 && item.Number == "100" && item.UnitNumber == 3 && item.GroupTypeNumber == 1 && !item.IsWarehouseRent);
    }

    [Fact]
    public async Task Artikel_zu_alten_Schluesseln_und_Nummern_auch_nicht_aktive_jeder_einmal()
    {
        var sales = _groups.Add(1, "Verkauf");
        var byKey = await SeedAsync("100", "Karton", sales, isActive: false, legacyId: 11);
        var byNumber = await SeedAsync("200", "Decke", sales, legacyId: 12);
        await SeedAsync("300", "Band", sales, legacyId: 13);
        _reader.ListByNumbersAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ItemDefinition>)_items.All.Where(item => call.Arg<IReadOnlyCollection<string>>().Contains(item.Number)).ToList());

        var result = await new FindTabletItemsHandler(_items, _reader, _groups, Service())
            .Handle(new FindTabletItems([11, 0, 99], [" 200 ", "100"]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(item => item.Id).Should().Equal(byKey.Id.Value, byNumber.Id.Value);
        result.Value[0].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Artikel_nach_Ids_mit_Gruppe_Kurzbezeichnung_und_Funktion_in_der_Reihenfolge_der_Anfrage()
    {
        var service = _groups.Add(2, "Dienstleistung");
        var function = Guid.NewGuid();
        var packer = ItemDefinition.Create(ItemId.New(), new ItemValues
        {
            Name = "Möbelpacker",
            Number = "900",
            Number1 = "MP",
            GroupId = service.Id,
            EmployeeFunctionId = function,
            IsActive = false,
        }, legacyId: 77);
        await _items.AddAsync(packer);
        var box = await SeedAsync("100", "Karton", null);
        _reader.ListByIdsAsync(Arg.Any<IReadOnlyCollection<ItemId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ItemDefinition>)_items.All.Where(item => call.Arg<IReadOnlyCollection<ItemId>>().Contains(item.Id)).ToList());

        var result = await new ListTabletItemsByIdsHandler(_reader, _groups, Service())
            .Handle(new ListTabletItemsByIds([packer.Id.Value, Guid.NewGuid(), box.Id.Value]), CancellationToken.None);

        result.Value.Select(item => item.Id).Should().Equal(packer.Id.Value, box.Id.Value);
        result.Value[0].Should().Match<TabletItemDto>(item =>
            item.Number1 == "MP" && item.GroupName == "Dienstleistung" && item.GroupTypeNumber == 2
            && item.EmployeeFunctionId == function && item.LegacyId == 77 && !item.IsActive);
        result.Value[1].GroupName.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Recht_der_Schnittstelle_verboten()
    {
        var result = await new ListTabletItemsHandler(_items, _groups, ItemTestUser.Editor()).Handle(new ListTabletItems(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Mehr_als_200_Nummern_lehnt_die_Pruefung_ab()
    {
        var result = await new FindTabletItemsValidator().ValidateAsync(
            new FindTabletItems([], Enumerable.Range(1, 201).Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()));

        result.IsValid.Should().BeFalse();
    }
}
