using System.Globalization;
using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Item.Tests.Items;

/// <summary>
/// <see cref="ListEmptyMaterialSlipItems"/> (Entwurf Materialschein MS-11, 8.4; Paket PZ): aktive Artikel
/// mit «drucken auf Materialschein (leer)» der Arten Verkauf und Miete ohne Lagermiete, Hilfsartikel
/// eingeschlossen, nach Bezeichnung; Original usp_ORDE_GetOrderDetailSalesRent mit @IsDelivery = 2.
/// </summary>
public sealed class EmptyMaterialSlipItemQueriesTests
{
    private readonly ItemTestGroups _groups = new();
    private readonly InMemoryItemRepository _items;
    private readonly RecordingSearch _search;
    private readonly ItemGroup _sale;
    private readonly ItemGroup _rent;

    public EmptyMaterialSlipItemQueriesTests()
    {
        _items = new InMemoryItemRepository(_groups);
        _search = new RecordingSearch(_items);
        _sale = _groups.Add(EmptyMaterialSlipItemRules.SaleTypeNumber, "Verkauf");
        _rent = _groups.Add(EmptyMaterialSlipItemRules.RentTypeNumber, "Miete");
    }

    private ListEmptyMaterialSlipItemsHandler Handler(ItemTestUser? user = null) => new(_search, _groups, user ?? ItemTestUser.WithoutRights());

    private async Task<ItemDefinition> SeedAsync(
        string number,
        string name,
        ItemGroup? group,
        bool onEmptySlip = true,
        bool isActive = true,
        string number4 = "",
        string nameFr = "")
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Number = number,
                Number4 = number4,
                Name = name,
                NameFr = nameFr,
                GroupId = group?.Id,
                PrintOnEmptyMaterialSlip = onEmptySlip,
                IsActive = isActive,
            });
        await _items.AddAsync(item);
        return item;
    }

    [Fact]
    public async Task Nur_aktive_Artikel_mit_Kennzeichen_der_Arten_Verkauf_und_Miete_ohne_Lagermiete_nach_Bezeichnung()
    {
        var storage = _groups.Add(EmptyMaterialSlipItemRules.RentTypeNumber, "Lagermiete", isWarehouseRent: true);
        var service = _groups.Add(2, "Dienstleistung");

        var carton = await SeedAsync("M-100", "Umzugskarton", _rent);
        var tape = await SeedAsync("V-200", "klebeband", _sale);
        var paper = await SeedAsync("V-300", "Älteres Seidenpapier", _sale, number4: "M-100");
        await SeedAsync("M-101", "Kleiderbox inaktiv", _rent, isActive: false);
        await SeedAsync("V-201", "Klebeband ohne Kennzeichen", _sale, onEmptySlip: false);
        await SeedAsync("L-1", "Lagerplatz", storage);
        await SeedAsync("D-1", "Packen", service);
        await SeedAsync("X-1", "Ohne Gruppe", group: null);
        var deleted = await SeedAsync("V-400", "Gelöscht", _sale);
        deleted.MarkDeleted(DateTimeOffset.UnixEpoch, "test");

        var result = await Handler().Handle(new ListEmptyMaterialSlipItems(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(item => item.Name).Should().Equal(
            ["Älteres Seidenpapier", "klebeband", "Umzugskarton"],
            "nach Bezeichnung de-CH ohne Gross- und Kleinschreibung, Ä bei A");
        result.Value.Select(item => item.Id).Should().Equal(paper.Id.Value, tape.Id.Value, carton.Id.Value);
        result.Value.Should().OnlyContain(item => item.PrintOnEmptyMaterialSlip && item.IsActive && !item.IsWarehouseRent);
        result.Value[0].IsHelperItem.Should().BeTrue("Hilfsartikel bleiben wie im Original");
        result.Value[0].GroupTypeNumber.Should().Be(1);
        result.Value[2].GroupTypeNumber.Should().Be(3);
        result.Value.Should().OnlyContain(item => item.Language == "de");
    }

    [Fact]
    public async Task Sucht_je_Gruppenart_aktiv_mit_Hilfsartikeln_und_liest_alle_Seiten()
    {
        for (var index = 0; index < EmptyMaterialSlipItemRules.PageSize; index++)
        {
            await SeedAsync("V-" + index.ToString("D4", CultureInfo.InvariantCulture), "Verkauf " + index.ToString("D4", CultureInfo.InvariantCulture), _sale, onEmptySlip: index % 2 == 0);
        }

        var late = await SeedAsync("Z-9999", "Zuletzt", _sale);
        await SeedAsync("M-1", "Mietkiste", _rent);

        var result = await Handler().Handle(new ListEmptyMaterialSlipItems(), CancellationToken.None);

        result.Value.Should().HaveCount((EmptyMaterialSlipItemRules.PageSize / 2) + 2);
        result.Value.Select(item => item.Id).Should().Contain(late.Id.Value, "der Artikel auf der zweiten Seite fehlt nicht");
        _search.Criteria.Select(criteria => (criteria.GroupTypeNumber, criteria.Skip)).Should().Equal(
            (1, 0), (1, EmptyMaterialSlipItemRules.PageSize), (3, 0));
        _search.Criteria.Should().OnlyContain(criteria =>
            criteria.Text == null
            && criteria.IsActive == true
            && criteria.GroupId == null
            && criteria.CategoryId == null
            && !criteria.ExcludeHelperItems
            && criteria.Take == EmptyMaterialSlipItemRules.PageSize);
    }

    [Fact]
    public async Task Bezeichnung_in_der_verlangten_Sprache_sonst_deutsch()
    {
        await SeedAsync("V-1", "Klebeband", _sale, nameFr: "Ruban adhésif");
        await SeedAsync("M-1", "Umzugskarton", _rent);

        var result = await Handler().Handle(new ListEmptyMaterialSlipItems("fr"), CancellationToken.None);

        result.Value.Select(item => (item.Name, item.IsNameTranslated, item.Language)).Should().Equal(
            ("Ruban adhésif", true, "fr"),
            ("Umzugskarton", false, "fr"));
    }

    [Fact]
    public async Task Ohne_passenden_Artikel_leer()
    {
        await SeedAsync("V-1", "Klebeband", _sale, onEmptySlip: false);

        var result = await Handler().Handle(new ListEmptyMaterialSlipItems(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Nur_mit_Anmeldung_ohne_Recht_der_Maske_Artikel()
    {
        await SeedAsync("V-1", "Klebeband", _sale);

        var anonymous = await Handler(ItemTestUser.Anonymous()).Handle(new ListEmptyMaterialSlipItems(), CancellationToken.None);
        var signedIn = await Handler(ItemTestUser.WithoutRights()).Handle(new ListEmptyMaterialSlipItems(), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        signedIn.Value.Should().ContainSingle();
        _search.Criteria.Should().HaveCount(2, "nur der angemeldete Aufruf sucht, je Gruppenart einmal");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("de", true)]
    [InlineData("fr", true)]
    [InlineData("en", true)]
    [InlineData("xx", false)]
    public void Sprache_wie_die_Artikelauswahl(string? language, bool valid)
    {
        var validation = new ListEmptyMaterialSlipItemsValidator().Validate(new ListEmptyMaterialSlipItems(language));

        validation.IsValid.Should().Be(valid);
    }

    [Fact]
    public void Regel_verlangt_Kennzeichen_aktiv_nicht_geloescht_und_Gruppe_Verkauf_oder_Miete_ohne_Lagermiete()
    {
        var storage = ItemGroup.Create(ItemGroupId.New(), 3, string.Empty, "Lagermiete", 0, false, false, true);
        static ItemDefinition Item(bool onEmptySlip = true, bool isActive = true) =>
            ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "A", Name = "Artikel", PrintOnEmptyMaterialSlip = onEmptySlip, IsActive = isActive });
        var deleted = Item();
        deleted.MarkDeleted(DateTimeOffset.UnixEpoch, "test");

        EmptyMaterialSlipItemRules.IsOnEmptySlip(Item(), _sale).Should().BeTrue();
        EmptyMaterialSlipItemRules.IsOnEmptySlip(Item(), _rent).Should().BeTrue();
        EmptyMaterialSlipItemRules.IsOnEmptySlip(Item(onEmptySlip: false), _sale).Should().BeFalse();
        EmptyMaterialSlipItemRules.IsOnEmptySlip(Item(isActive: false), _sale).Should().BeFalse();
        EmptyMaterialSlipItemRules.IsOnEmptySlip(deleted, _sale).Should().BeFalse();
        EmptyMaterialSlipItemRules.IsOnEmptySlip(Item(), storage).Should().BeFalse();
        EmptyMaterialSlipItemRules.IsOnEmptySlip(Item(), null).Should().BeFalse();
        EmptyMaterialSlipItemRules.GroupTypeNumbers.Should().Equal(1, 3);
    }

    /// <summary>Reicht an das Repository im Arbeitsspeicher weiter und merkt sich jede Suche.</summary>
    private sealed class RecordingSearch(InMemoryItemRepository inner) : IItemRepository
    {
        public List<ItemSearchCriteria> Criteria { get; } = [];

        public Task<ItemSearchResult> SearchAsync(ItemSearchCriteria criteria, CancellationToken cancellationToken = default)
        {
            Criteria.Add(criteria);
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
