using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Item.Tests.Items;

/// <summary>
/// <see cref="ListRentSaleItems"/>: je Mietartikel die Artikel, deren 4. Nummer seine Nummer trägt
/// (Entwurf Mietkonto VM-6; Original usp_CUST_RENT_SaleItemBalanceRentAccountDetail).
/// </summary>
public sealed class RentSaleItemQueriesTests
{
    private readonly InMemoryItemRepository _items = new(new ItemTestGroups());
    private readonly CountingSearch _search;
    private readonly ItemReader _reader;

    public RentSaleItemQueriesTests()
    {
        _search = new CountingSearch(_items);
        _reader = new ItemReader(_items);
    }

    private ListRentSaleItemsHandler Handler(ItemTestUser? user = null) => new(_reader, _search, user ?? ItemTestUser.WithoutRights());

    private async Task<ItemDefinition> SeedAsync(string number, string number4 = "", string name = "Artikel", bool isActive = true)
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = number, Number4 = number4, Name = name, IsActive = isActive });
        await _items.AddAsync(item);
        return item;
    }

    [Fact]
    public async Task Je_Mietartikel_die_Artikel_mit_seiner_Nummer_als_4_Nummer_in_der_Reihenfolge_der_Anfrage()
    {
        var crate = await SeedAsync("M-100", name: "Mietkiste");
        var trolley = await SeedAsync("M-200", name: "Rollwagen");
        var crateSale = await SeedAsync("V-100", "m-100", "Kiste Verkauf", isActive: false);
        var crateSale2 = await SeedAsync("V-101", "M-100", "Kiste Verkauf 2");
        await SeedAsync("V-102", "M-1000", "Andere Kiste");
        await SeedAsync("M-100 B", name: "Nummer im Namen M-100");
        var trolleySale = await SeedAsync("V-200", "M-200");

        var result = await Handler().Handle(
            new ListRentSaleItems([trolley.Id.Value, Guid.Empty, crate.Id.Value, Guid.NewGuid(), trolley.Id.Value]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value[0].Should().BeEquivalentTo(new RentSaleItemDto(trolley.Id.Value, [trolleySale.Id.Value]));
        result.Value[1].RentItemId.Should().Be(crate.Id.Value);
        result.Value[1].SaleItemIds.Should().Equal(crateSale.Id.Value, crateSale2.Id.Value);
        _reader.Calls.Should().ContainSingle("die Mietartikel werden in einem Zugriff gelesen");
    }

    [Fact]
    public async Task Ohne_Verkaufsartikel_leer_ohne_Nummer_ohne_Suche()
    {
        var lonely = await SeedAsync("M-300");
        var blank = await SeedAsync(string.Empty, name: "Ohne Nummer");
        await SeedAsync("V-900", name: "Kein Hilfsartikel");

        var result = await Handler().Handle(new ListRentSaleItems([lonely.Id.Value, blank.Id.Value]), CancellationToken.None);

        result.Value.Should().HaveCount(2);
        result.Value.Should().OnlyContain(entry => entry.SaleItemIds.Count == 0, "eine leere Nummer trifft nicht jeden Artikel ohne 4. Nummer");
        _search.Searches.Should().Equal("M-300");
    }

    [Fact]
    public async Task Gleiche_Nummern_werden_einmal_gesucht_und_alle_Seiten_gelesen()
    {
        var first = await SeedAsync("7");
        var second = await SeedAsync(" 7 ", name: "Zweiter Mietartikel");
        for (var index = 0; index < 250; index++)
        {
            await SeedAsync("A-" + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), name: "Treffer 7");
        }

        var late = await SeedAsync("Z-999", "7", "Verkauf ganz hinten");

        var result = await Handler().Handle(new ListRentSaleItems([first.Id.Value, second.Id.Value]), CancellationToken.None);

        result.Value.Should().HaveCount(2).And.OnlyContain(entry => entry.SaleItemIds.SequenceEqual(new[] { late.Id.Value }));
        _search.Searches.Should().Equal(["7", "7"], "eine Nummer, zwei Seiten zu 200");
        _search.Skips.Should().Equal(0, RentSaleItemRules.PageSize);
    }

    [Fact]
    public async Task Nur_mit_Anmeldung_und_hoechstens_200_Ids()
    {
        var crate = await SeedAsync("M-100");

        var anonymous = await Handler(ItemTestUser.Anonymous()).Handle(new ListRentSaleItems([crate.Id.Value]), CancellationToken.None);
        var tooMany = await Handler().Handle(new ListRentSaleItems([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())]), CancellationToken.None);
        var none = await Handler().Handle(new ListRentSaleItems([]), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        tooMany.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        none.Value.Should().BeEmpty();
        _reader.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Vergleich_getrimmt_ohne_Gross_und_Kleinschreibung_nie_leer_nie_geloescht()
    {
        var sale = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "V-1", Number4 = "Abc", Name = "Verkauf" });
        var helperless = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "V-2", Name = "Ohne 4. Nummer" });
        var deleted = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "V-3", Number4 = "ABC", Name = "Gelöscht" });
        deleted.MarkDeleted(DateTimeOffset.UnixEpoch, "test");

        RentSaleItemRules.IsSaleItemOf("  aBC ", sale).Should().BeTrue();
        RentSaleItemRules.IsSaleItemOf("AB", sale).Should().BeFalse();
        RentSaleItemRules.IsSaleItemOf(" ", helperless).Should().BeFalse();
        RentSaleItemRules.IsSaleItemOf(null, helperless).Should().BeFalse();
        RentSaleItemRules.IsSaleItemOf("ABC", deleted).Should().BeFalse();
    }

    /// <summary>Gebündelter Lesezugriff über die Artikel im Arbeitsspeicher; zählt die Zugriffe.</summary>
    private sealed class ItemReader(InMemoryItemRepository items) : IItemBatchReader
    {
        public List<IReadOnlyCollection<ItemId>> Calls { get; } = [];

        public Task<IReadOnlyList<ItemDefinition>> ListByIdsAsync(IReadOnlyCollection<ItemId> ids, CancellationToken cancellationToken = default)
        {
            Calls.Add(ids);
            return Task.FromResult<IReadOnlyList<ItemDefinition>>([.. items.All.Where(item => !item.IsDeleted && ids.Contains(item.Id))]);
        }

        public Task<IReadOnlyList<ItemDefinition>> ListByNumbersAsync(IReadOnlyCollection<string> numbers, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ItemPrice>> ListPricesByItemsAsync(IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ItemDefinition>> ListActiveByFunctionsAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>Reicht an das Repository im Arbeitsspeicher weiter und merkt sich jede Suche.</summary>
    private sealed class CountingSearch(InMemoryItemRepository inner) : IItemRepository
    {
        public List<string?> Searches { get; } = [];

        public List<int> Skips { get; } = [];

        public Task<ItemSearchResult> SearchAsync(ItemSearchCriteria criteria, CancellationToken cancellationToken = default)
        {
            Searches.Add(criteria.Text);
            Skips.Add(criteria.Skip);
            criteria.ExcludeHelperItems.Should().BeFalse();
            criteria.IsActive.Should().BeNull();
            return inner.SearchAsync(criteria, cancellationToken);
        }

        public Task<int> CountPricesAsync(ItemId id, CancellationToken cancellationToken = default) => inner.CountPricesAsync(id, cancellationToken);

        public Task<ItemDefinition?> GetByIdAsync(ItemId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);

        public Task AddAsync(ItemDefinition entity, CancellationToken cancellationToken = default) => inner.AddAsync(entity, cancellationToken);

        public void Update(ItemDefinition entity) => inner.Update(entity);

        public void Remove(ItemDefinition entity) => inner.Remove(entity);

        public Task<bool> ExistsAsync(ItemId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);
    }
}
