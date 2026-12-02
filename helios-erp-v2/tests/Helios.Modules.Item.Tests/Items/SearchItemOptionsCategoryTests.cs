using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Items;

namespace Helios.Modules.Item.Tests.Items;

/// <summary>
/// Filter «Artikelkategorie» der Artikelauswahl (Entwurf Lager VL-1, Paket LZ): <c>CategoryId</c> ist
/// der letzte Parameter von <see cref="SearchItemOptions"/> und geht an <c>ItemSearchCriteria.CategoryId</c>.
/// </summary>
public sealed class SearchItemOptionsCategoryTests
{
    private readonly ItemTestGroups _groups = new();

    private readonly InMemoryItemRepository _repository;

    public SearchItemOptionsCategoryTests()
    {
        _repository = new InMemoryItemRepository(_groups);
    }

    private SearchItemOptionsHandler Handler() => new(_repository, _groups, ItemTestUser.WithoutRights());

    private async Task SeedAsync(string number, string name, ItemCategory? category = null)
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Name = name,
                Number = number,
                CategoryId = category?.Id,
                IsActive = true,
            });
        await _repository.AddAsync(item);
    }

    [Fact]
    public async Task Auswahl_filtert_nach_der_Artikelkategorie()
    {
        var boxes = ItemCategory.Create(ItemCategoryId.New(), "10", "Kisten");
        var other = ItemCategory.Create(ItemCategoryId.New(), "20", "Möbel");
        await SeedAsync("1000", "Kleiderbox", boxes);
        await SeedAsync("1001", "Bücherkiste", boxes);
        await SeedAsync("2000", "Schrank", other);
        await SeedAsync("3000", "Ohne Kategorie");

        var result = await Handler().Handle(new SearchItemOptions(CategoryId: boxes.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Select(item => item.Number).Should().Equal("1000", "1001");
        result.Value.TotalCount.Should().Be(2);
        _repository.LastCriteria!.CategoryId.Should().Be(boxes.Id);
    }

    [Fact]
    public async Task Ohne_oder_mit_leerer_Kategorie_gilt_kein_Filter()
    {
        var boxes = ItemCategory.Create(ItemCategoryId.New(), "10", "Kisten");
        await SeedAsync("1000", "Kleiderbox", boxes);
        await SeedAsync("3000", "Ohne Kategorie");

        var without = await Handler().Handle(new SearchItemOptions(), default);
        _repository.LastCriteria!.CategoryId.Should().BeNull();
        var empty = await Handler().Handle(new SearchItemOptions(CategoryId: Guid.Empty), default);
        _repository.LastCriteria!.CategoryId.Should().BeNull("eine leere Id gilt als nicht angegeben");

        without.Value.TotalCount.Should().Be(2);
        empty.Value.TotalCount.Should().Be(2);
    }

    [Fact]
    public void Vorhandene_Aufrufe_mit_Positionen_bleiben_gueltig()
    {
        // Positionale Aufrufe der acht bisherigen Parameter setzen die Kategorie nicht.
        var query = new SearchItemOptions("Karton", 1, null, false, false, 2, 50, "fr");

        query.CategoryId.Should().BeNull();
        query.Language.Should().Be("fr");
        query.PageSize.Should().Be(50);
    }
}
