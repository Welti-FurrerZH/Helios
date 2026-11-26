using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Item.Tests.Items;

public sealed class ItemHandlerTests
{
    private const int Sale = 1;
    private const int Rent = 3;

    private readonly ItemTestGroups _groups = new();
    private readonly ItemTestCategories _categories = new();
    private readonly InMemoryItemRepository _repository;

    public ItemHandlerTests()
    {
        _repository = new InMemoryItemRepository(_groups);
    }

    private static ItemData Data(
        string name,
        string? number = null,
        Guid? groupId = null,
        Guid? categoryId = null,
        bool isActive = true,
        string? number4 = null,
        decimal purchasePrice = 0m) =>
        new(
            name,
            Description: null,
            number,
            Number1: null,
            Number2: null,
            Number3: null,
            number4,
            groupId,
            categoryId,
            UnitNumber: 0,
            Manufacturer: null,
            purchasePrice,
            ValuePrice: 0m,
            Volume: 0m,
            MinQuantity: 0m,
            QuantityOnPallet: 0m,
            LedgerAccountDomesticId: null,
            LedgerAccountExportId: null,
            VatCodeDomesticId: null,
            VatCodeExportId: null,
            EmployeeFunctionId: null,
            VehicleFunctionId: null,
            DepartmentId: null,
            IsDiscountAllowed: false,
            IsFlatPrice: false,
            IsOverwritable: false,
            HasSerialNumbers: false,
            IsWarehouseBox: false,
            PrintOnEmptyMaterialSlip: false,
            isActive);

    private async Task<ItemDefinition> SeedAsync(
        string number,
        string name,
        ItemGroup? group = null,
        ItemCategory? category = null,
        bool isActive = true,
        string? number4 = null)
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Name = name,
                Number = number,
                Number4 = number4,
                GroupId = group?.Id,
                CategoryId = category?.Id,
                IsActive = isActive,
            });
        await _repository.AddAsync(item);
        return item;
    }

    private ItemCategory SeedCategory(string number, string name)
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), number, name);
        _categories.Seed(category);
        return category;
    }

    private CreateItemHandler CreateHandler(ItemTestUser user) => new(_repository, _groups, _categories, user);

    private UpdateItemHandler UpdateHandler(ItemTestUser user) => new(_repository, _groups, _categories, user);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await CreateHandler(ItemTestUser.Reader()).Handle(new CreateItem(Data("Karton")), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Artikel_an_und_gibt_seine_Id_zurueck()
    {
        var group = _groups.Add(Sale, "Verpackung");
        var category = SeedCategory("1", "Material");

        var result = await CreateHandler(ItemTestUser.Editor()).Handle(
            new CreateItem(Data(" Umzugskarton ", " 1000 ", group.Id.Value, category.Id.Value, purchasePrice: 2.5m)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Umzugskarton");
        created.Number.Should().Be("1000");
        created.GroupId.Should().Be(group.Id);
        created.CategoryId.Should().Be(category.Id);
        created.PurchasePrice.Should().Be(2.5m);
        created.IsActive.Should().BeTrue();
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_erlaubt_dieselbe_Artikelnummer_mehrfach()
    {
        await SeedAsync("1000", "Karton Miete");

        var result = await CreateHandler(ItemTestUser.Editor()).Handle(new CreateItem(Data("Karton Verkauf", "1000")), default);

        result.IsSuccess.Should().BeTrue("Hilfsartikel tragen dieselbe Nummer wie ihr Hauptartikel");
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_mit_unbekannter_Gruppe_oder_Kategorie_wird_abgelehnt()
    {
        var handler = CreateHandler(ItemTestUser.Editor());

        var unknownGroup = await handler.Handle(new CreateItem(Data("Karton", groupId: Guid.NewGuid())), default);
        var unknownCategory = await handler.Handle(new CreateItem(Data("Karton", categoryId: Guid.NewGuid())), default);

        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.item.group_not_found");
        unknownCategory.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.item.category_not_found");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var result = await CreateHandler(ItemTestUser.Editor()).Handle(
            new CreateItem(Data("Karton", purchasePrice: -1m)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.item.amount_out_of_range");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await UpdateHandler(ItemTestUser.Reader()).Handle(
            new UpdateItem(item.Id.Value, item.Version, Data("Kiste", "1000")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        item.Name.Should().Be("Karton");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_die_Angaben()
    {
        var item = await SeedAsync("1000", "Karton");
        var group = _groups.Add(Rent, "Mietmaterial");

        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(item.Id.Value, item.Version, Data("Kleiderbox", "1001", group.Id.Value, isActive: false)), default);

        result.IsSuccess.Should().BeTrue();
        item.Name.Should().Be("Kleiderbox");
        item.Number.Should().Be("1001");
        item.GroupId.Should().Be(group.Id);
        item.IsActive.Should().BeFalse();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_unbekannten_Artikels_meldet_nicht_gefunden()
    {
        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(Guid.NewGuid(), 0, Data("Karton")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_meldet_Konflikt()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(item.Id.Value, item.Version + 1, Data("Kiste", "1000")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        item.Name.Should().Be("Karton", "der Artikel bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_behaelt_den_Verweis_auf_eine_inzwischen_geloeschte_Gruppe()
    {
        var group = _groups.Add(Sale, "Verpackung");
        var item = await SeedAsync("1000", "Karton", group);
        _groups.Remove(group);

        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(item.Id.Value, item.Version, Data("Karton gross", "1000", group.Id.Value)), default);

        result.IsSuccess.Should().BeTrue("ein unveränderter Verweis wird nicht erneut geprüft");
        item.Name.Should().Be("Karton gross");
        item.GroupId.Should().Be(group.Id);
    }

    [Fact]
    public async Task Update_auf_eine_unbekannte_Kategorie_wird_abgelehnt()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(item.Id.Value, item.Version, Data("Karton", "1000", categoryId: Guid.NewGuid())), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.item.category_not_found");
        item.CategoryId.Should().BeNull();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(item.Id.Value, item.Version, Data(new string('x', ItemDefinition.NameMaxLength + 1), "1000")), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.item.name_too_long");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_den_Artikel()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(item.Id.Value, item.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(item);
    }

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var item = await SeedAsync("1000", "Karton");
        var user = new ItemTestUser(ItemPermissions.View, ItemPermissions.Edit);

        var result = await new DeleteItemHandler(_repository, user).Handle(new DeleteItem(item.Id.Value, item.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Versionsmarke_meldet_Konflikt()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(item.Id.Value, item.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_unbekannten_Artikels_meldet_nicht_gefunden()
    {
        var result = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Delete_eines_Artikels_mit_Preisen_wird_abgelehnt()
    {
        var item = await SeedAsync("1000", "Karton");
        _repository.PriceCounts[item.Id] = 3;

        var result = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(item.Id.Value, item.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Message.Should().Be(
            "Der Artikel hat noch 3 Preise in Preislisten und kann nicht gelöscht werden. "
            + "Bitte zuerst in der Maske «Artikelpreise» die Preise entfernen.");
        _repository.All.Should().ContainSingle();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_eines_Artikels_mit_einem_einzigen_Preis_nennt_ihn_in_der_Einzahl()
    {
        var item = await SeedAsync("1000", "Karton");
        _repository.PriceCounts[item.Id] = 1;

        var result = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(item.Id.Value, item.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Message.Should().StartWith("Der Artikel hat noch einen Preis in Preislisten und kann nicht gelöscht werden.");
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_prueft_Recht_und_Versionsmarke_vor_den_Preisen()
    {
        var item = await SeedAsync("1000", "Karton");
        _repository.PriceCounts[item.Id] = 2;
        var withoutDelete = new ItemTestUser(ItemPermissions.View, ItemPermissions.Edit);

        var forbidden = await new DeleteItemHandler(_repository, withoutDelete).Handle(
            new DeleteItem(item.Id.Value, item.Version), default);
        var stale = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(item.Id.Value, item.Version + 1), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        stale.Errors.Should().ContainSingle().Which.Message.Should().Contain("inzwischen von jemand anderem geändert");
    }

    [Fact]
    public async Task Delete_gelingt_wenn_nur_ein_anderer_Artikel_Preise_hat()
    {
        var item = await SeedAsync("1000", "Karton");
        var other = await SeedAsync("2000", "Kiste");
        _repository.PriceCounts[other.Id] = 5;

        var result = await new DeleteItemHandler(_repository, ItemTestUser.Editor()).Handle(
            new DeleteItem(item.Id.Value, item.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(other);
    }

    // ---- Liste und Einzelabruf ---------------------------------------------

    [Fact]
    public async Task List_ohne_Leserecht_wird_abgelehnt()
    {
        await SeedAsync("1000", "Karton");

        var result = await new ListItemsHandler(_repository, ItemTestUser.WithoutRights()).Handle(new ListItems(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_eine_Seite_in_der_Reihenfolge_der_Artikelnummer_und_die_Gesamtzahl()
    {
        await SeedAsync("3000", "Palette");
        await SeedAsync("1000", "Karton");
        await SeedAsync("2000", "Kiste");

        var handler = new ListItemsHandler(_repository, ItemTestUser.Reader());
        var first = await handler.Handle(new ListItems(Page: 1, PageSize: 2), default);
        var second = await handler.Handle(new ListItems(Page: 2, PageSize: 2), default);

        first.IsSuccess.Should().BeTrue();
        first.Value.Items.Select(item => item.Number).Should().Equal("1000", "2000");
        first.Value.TotalCount.Should().Be(3);
        first.Value.TotalPages.Should().Be(2);
        first.Value.HasNextPage.Should().BeTrue();
        second.Value.Items.Select(item => item.Number).Should().Equal("3000");
        second.Value.Page.Should().Be(2);
    }

    [Fact]
    public async Task List_sucht_in_Bezeichnung_und_Nummern_und_filtert_nach_Aktiv_Gruppe_und_Kategorie()
    {
        var group = _groups.Add(Sale, "Verpackung");
        var category = SeedCategory("1", "Material");
        await SeedAsync("1000", "Umzugskarton", group, category);
        await SeedAsync("2000", "Kleiderbox", isActive: false);
        await SeedAsync("3000", "Palette", number4: "KARTON-H");

        var handler = new ListItemsHandler(_repository, ItemTestUser.Reader());
        var byText = await handler.Handle(new ListItems(Search: " karton "), default);
        var inactive = await handler.Handle(new ListItems(IsActive: false), default);
        var byGroup = await handler.Handle(new ListItems(GroupId: group.Id.Value), default);
        var byCategory = await handler.Handle(new ListItems(CategoryId: category.Id.Value), default);

        byText.Value.Items.Select(item => item.Number).Should().Equal("1000", "3000");
        inactive.Value.Items.Select(item => item.Number).Should().Equal("2000");
        byGroup.Value.Items.Select(item => item.Number).Should().Equal("1000");
        byCategory.Value.Items.Select(item => item.Number).Should().Equal("1000");
    }

    [Fact]
    public async Task List_begrenzt_Seite_und_Seitengroesse()
    {
        var handler = new ListItemsHandler(_repository, ItemTestUser.Reader());

        var result = await handler.Handle(new ListItems(Page: 0, PageSize: 100_000), default);

        result.Value.Page.Should().Be(1);
        result.Value.PageSize.Should().Be(PagedQuery.MaxPageSize);
        var criteria = _repository.LastCriteria;
        criteria.Should().NotBeNull();
        criteria!.Skip.Should().Be(0);
        criteria.Take.Should().Be(PagedQuery.MaxPageSize);
    }

    [Fact]
    public async Task Get_liefert_den_Artikel_mit_allen_Angaben()
    {
        var item = await SeedAsync("1000", "Karton");

        var result = await new GetItemHandler(_repository, ItemTestUser.Reader()).Handle(new GetItem(item.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(item.Id.Value);
        result.Value.Name.Should().Be("Karton");
        result.Value.Number.Should().Be("1000");
        result.Value.Version.Should().Be(item.Version);
    }

    [Fact]
    public async Task Get_unbekannten_Artikels_meldet_nicht_gefunden_und_ohne_Leserecht_verboten()
    {
        var item = await SeedAsync("1000", "Karton");

        var unknown = await new GetItemHandler(_repository, ItemTestUser.Reader()).Handle(new GetItem(Guid.NewGuid()), default);
        var forbidden = await new GetItemHandler(_repository, ItemTestUser.WithoutRights()).Handle(new GetItem(item.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Auswahl für andere Masken -----------------------------------------

    [Fact]
    public async Task Auswahl_verlangt_eine_Anmeldung_aber_kein_Recht_auf_die_Maske()
    {
        await SeedAsync("1000", "Karton");

        var anonymous = await new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.Anonymous())
            .Handle(new SearchItemOptions(), default);
        var withoutRights = await new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.WithoutRights())
            .Handle(new SearchItemOptions(), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        withoutRights.IsSuccess.Should().BeTrue();
        withoutRights.Value.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Auswahl_laesst_nicht_aktive_Artikel_und_Hilfsartikel_weg_ausser_sie_werden_verlangt()
    {
        await SeedAsync("1000", "Karton");
        await SeedAsync("2000", "Kiste", isActive: false);
        await SeedAsync("3000", "Karton Verkauf", number4: "H");

        var handler = new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.WithoutRights());
        var standard = await handler.Handle(new SearchItemOptions(), default);
        var all = await handler.Handle(new SearchItemOptions(IncludeInactive: true, IncludeHelperItems: true), default);

        standard.Value.Items.Select(item => item.Number).Should().Equal("1000");
        all.Value.Items.Select(item => item.Number).Should().Equal("1000", "2000", "3000");
        all.Value.Items.Single(item => item.Number == "3000").IsHelperItem.Should().BeTrue();
        all.Value.Items.Single(item => item.Number == "2000").IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Auswahl_filtert_nach_dem_Typ_der_Gruppe_und_nennt_ihn()
    {
        var sale = _groups.Add(Sale, "Verpackung");
        var rent = _groups.Add(Rent, "Mietmaterial", isWarehouseRent: true);
        await SeedAsync("1000", "Karton", sale);
        await SeedAsync("2000", "Kleiderbox", rent);
        await SeedAsync("3000", "Ohne Gruppe");

        var handler = new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.WithoutRights());
        var rentOnly = await handler.Handle(new SearchItemOptions(GroupTypeNumber: Rent), default);
        var all = await handler.Handle(new SearchItemOptions(), default);

        var box = rentOnly.Value.Items.Should().ContainSingle().Subject;
        box.Number.Should().Be("2000");
        box.GroupId.Should().Be(rent.Id.Value);
        box.GroupTypeNumber.Should().Be(Rent);
        box.IsWarehouseRent.Should().BeTrue();

        all.Value.TotalCount.Should().Be(3);
        all.Value.Items.Single(item => item.Number == "1000").GroupTypeNumber.Should().Be(Sale);
        all.Value.Items.Single(item => item.Number == "3000").GroupTypeNumber.Should().Be(ItemGroup.NoType);
    }

    [Fact]
    public async Task Auswahl_sucht_und_blaettert()
    {
        await SeedAsync("1000", "Karton klein");
        await SeedAsync("1001", "Karton gross");
        await SeedAsync("2000", "Kiste");

        var handler = new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.WithoutRights());
        var result = await handler.Handle(new SearchItemOptions(Search: "KARTON", Page: 2, PageSize: 1), default);

        result.Value.Items.Select(item => item.Number).Should().Equal("1001");
        result.Value.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Einzelne_Auswahl_liefert_auch_einen_nicht_aktiven_Artikel()
    {
        var rent = _groups.Add(Rent, "Mietmaterial");
        var item = await SeedAsync("2000", "Kleiderbox", rent, isActive: false);

        var found = await new GetItemOptionHandler(_repository, _groups, ItemTestUser.WithoutRights())
            .Handle(new GetItemOption(item.Id.Value), default);
        var unknown = await new GetItemOptionHandler(_repository, _groups, ItemTestUser.WithoutRights())
            .Handle(new GetItemOption(Guid.NewGuid()), default);
        var anonymous = await new GetItemOptionHandler(_repository, _groups, ItemTestUser.Anonymous())
            .Handle(new GetItemOption(item.Id.Value), default);

        found.IsSuccess.Should().BeTrue();
        found.Value.Name.Should().Be("Kleiderbox");
        found.Value.IsActive.Should().BeFalse();
        found.Value.GroupTypeNumber.Should().Be(Rent);
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Kategorien_fuer_die_Auswahl_sind_nach_Bezeichnung_sortiert_und_verlangen_nur_eine_Anmeldung()
    {
        SeedCategory("2", "Verpackung");
        SeedCategory("1", "Dienstleistung");

        var listed = await new ListItemCategoryOptionsHandler(_categories, ItemTestUser.WithoutRights())
            .Handle(new ListItemCategoryOptions(), default);
        var anonymous = await new ListItemCategoryOptionsHandler(_categories, ItemTestUser.Anonymous())
            .Handle(new ListItemCategoryOptions(), default);

        listed.Value.Select(category => category.Name).Should().Equal("Dienstleistung", "Verpackung");
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Mehrsprachige Texte (Entscheid C-025) -------------------------------

    private async Task<ItemDefinition> SeedTranslatedAsync()
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Number = "1000",
                Name = "Umzugskarton",
                NameFr = "Carton de déménagement",
                NameEn = "Moving box",
                Description = "Stabil, zweiwellig",
                DescriptionFr = "Solide, double cannelure",
            });
        await _repository.AddAsync(item);
        return item;
    }

    [Fact]
    public async Task Create_und_Update_speichern_die_Texte_je_Sprache()
    {
        var created = await CreateHandler(ItemTestUser.Editor()).Handle(
            new CreateItem(Data("Umzugskarton", "1000") with
            {
                Description = "Stabil",
                NameFr = " Carton  de déménagement ",
                DescriptionIt = "  Robusto\r\ndoppia onda ",
            }),
            default);

        created.IsSuccess.Should().BeTrue();
        var item = _repository.All.Should().ContainSingle().Subject;
        item.Name.Should().Be("Umzugskarton");
        item.NameFr.Should().Be("Carton de déménagement");
        item.NameIt.Should().BeEmpty();
        item.NameEn.Should().BeEmpty();
        item.Description.Should().Be("Stabil");
        item.DescriptionIt.Should().Be("Robusto\ndoppia onda");

        var updated = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(item.Id.Value, item.Version, Data("Umzugskarton", "1000") with { NameEn = "Moving box" }), default);

        updated.IsSuccess.Should().BeTrue();
        item.NameEn.Should().Be("Moving box");
        item.NameFr.Should().BeEmpty("eine nicht mehr gesendete Übersetzung ist gelöscht");
        item.DescriptionIt.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_lehnt_eine_zu_lange_Uebersetzung_ab_und_laesst_den_Artikel_unveraendert()
    {
        var item = await SeedTranslatedAsync();

        var result = await UpdateHandler(ItemTestUser.Editor()).Handle(
            new UpdateItem(
                item.Id.Value,
                item.Version,
                Data("Kiste", "1000") with { NameIt = new string('x', ItemDefinition.NameMaxLength + 1) }),
            default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.item.name_too_long");
        error.Message.Should().Contain("Italienisch");
        item.Name.Should().Be("Umzugskarton");
        item.NameFr.Should().Be("Carton de déménagement");
    }

    [Fact]
    public async Task Get_und_List_liefern_die_Texte_aller_Sprachen()
    {
        var item = await SeedTranslatedAsync();

        var single = await new GetItemHandler(_repository, ItemTestUser.Reader()).Handle(new GetItem(item.Id.Value), default);
        var list = await new ListItemsHandler(_repository, ItemTestUser.Reader()).Handle(new ListItems(), default);

        single.Value.Name.Should().Be("Umzugskarton");
        single.Value.NameFr.Should().Be("Carton de déménagement");
        single.Value.NameIt.Should().BeEmpty();
        single.Value.NameEn.Should().Be("Moving box");
        single.Value.Description.Should().Be("Stabil, zweiwellig");
        single.Value.DescriptionFr.Should().Be("Solide, double cannelure");
        single.Value.DescriptionEn.Should().BeEmpty();
        list.Value.Items.Should().ContainSingle().Which.NameEn.Should().Be("Moving box");
    }

    [Fact]
    public async Task Suche_findet_die_Bezeichnung_in_jeder_Sprache()
    {
        await SeedTranslatedAsync();
        await SeedAsync("2000", "Kiste");

        var list = new ListItemsHandler(_repository, ItemTestUser.Reader());
        var options = new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.WithoutRights());

        var french = await list.Handle(new ListItems(Search: "déménagement"), default);
        var english = await list.Handle(new ListItems(Search: "MOVING"), default);
        var german = await options.Handle(new SearchItemOptions(Search: "karton"), default);
        var englishOption = await options.Handle(new SearchItemOptions(Search: "moving box"), default);
        var none = await list.Handle(new ListItems(Search: "scatola"), default);

        french.Value.Items.Select(item => item.Number).Should().Equal("1000");
        english.Value.Items.Select(item => item.Number).Should().Equal("1000");
        german.Value.Items.Select(item => item.Number).Should().Equal("1000");
        englishOption.Value.Items.Select(item => item.Number).Should().Equal("1000");
        englishOption.Value.Items.Single().Name.Should().Be("Umzugskarton", "ohne Angabe einer Sprache kommt der deutsche Text");
        none.Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Auswahl_liefert_die_Texte_in_der_verlangten_Sprache_mit_Rueckgriff_auf_Deutsch()
    {
        await SeedTranslatedAsync();
        var handler = new SearchItemOptionsHandler(_repository, _groups, ItemTestUser.WithoutRights());

        var german = (await handler.Handle(new SearchItemOptions(), default)).Value.Items.Single();
        var french = (await handler.Handle(new SearchItemOptions(Language: "fr"), default)).Value.Items.Single();
        var english = (await handler.Handle(new SearchItemOptions(Language: " EN "), default)).Value.Items.Single();
        var italian = (await handler.Handle(new SearchItemOptions(Language: "it"), default)).Value.Items.Single();

        german.Language.Should().Be("de");
        german.Name.Should().Be("Umzugskarton");
        german.Description.Should().Be("Stabil, zweiwellig");
        german.IsNameTranslated.Should().BeTrue();
        german.IsDescriptionTranslated.Should().BeTrue();
        german.IsTranslated.Should().BeTrue();

        french.Language.Should().Be("fr");
        french.Name.Should().Be("Carton de déménagement");
        french.Description.Should().Be("Solide, double cannelure");
        french.IsTranslated.Should().BeTrue();

        english.Language.Should().Be("en");
        english.Name.Should().Be("Moving box");
        english.Description.Should().Be("Stabil, zweiwellig", "ohne englische Beschreibung gilt die deutsche");
        english.IsNameTranslated.Should().BeTrue();
        english.IsDescriptionTranslated.Should().BeFalse();
        english.IsTranslated.Should().BeFalse();

        italian.Language.Should().Be("it");
        italian.Name.Should().Be("Umzugskarton");
        italian.Description.Should().Be("Stabil, zweiwellig");
        italian.IsNameTranslated.Should().BeFalse();
        italian.IsDescriptionTranslated.Should().BeFalse();
        italian.IsTranslated.Should().BeFalse();
    }

    [Fact]
    public async Task Auswahl_ohne_Beschreibung_gilt_als_uebersetzt_wenn_die_Bezeichnung_uebersetzt_ist()
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "1000", Name = "Kiste", NameIt = "Cassa" });
        await _repository.AddAsync(item);

        var result = await new GetItemOptionHandler(_repository, _groups, ItemTestUser.WithoutRights())
            .Handle(new GetItemOption(item.Id.Value, "it"), default);

        result.Value.Name.Should().Be("Cassa");
        result.Value.Description.Should().BeEmpty();
        result.Value.IsDescriptionTranslated.Should().BeTrue("es gibt auch auf Deutsch keine Beschreibung");
        result.Value.IsTranslated.Should().BeTrue();
    }

    [Fact]
    public async Task Einzelne_Auswahl_liefert_die_verlangte_Sprache_und_ohne_Angabe_Deutsch()
    {
        var item = await SeedTranslatedAsync();
        var handler = new GetItemOptionHandler(_repository, _groups, ItemTestUser.WithoutRights());

        var standard = await handler.Handle(new GetItemOption(item.Id.Value), default);
        var french = await handler.Handle(new GetItemOption(item.Id.Value, "fr"), default);

        standard.Value.Name.Should().Be("Umzugskarton");
        standard.Value.Language.Should().Be("de");
        french.Value.Name.Should().Be("Carton de déménagement");
        french.Value.IsTranslated.Should().BeTrue();
    }

    [Fact]
    public void Pruefung_der_Auswahl_lehnt_eine_unbekannte_Sprache_ab()
    {
        new SearchItemOptionsValidator().Validate(new SearchItemOptions()).IsValid.Should().BeTrue();
        new SearchItemOptionsValidator().Validate(new SearchItemOptions(Language: "it")).IsValid.Should().BeTrue();
        new GetItemOptionValidator().Validate(new GetItemOption(Guid.NewGuid(), "FR")).IsValid.Should().BeTrue();

        var search = new SearchItemOptionsValidator().Validate(new SearchItemOptions(Language: "es"));
        var single = new GetItemOptionValidator().Validate(new GetItemOption(Guid.NewGuid(), "xx"));

        search.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(SearchItemOptions.Language))
            .Which.ErrorMessage.Should().Be(ItemRules.LanguageMessage);
        single.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(GetItemOption.Language));
    }

    [Fact]
    public void Pruefung_begrenzt_die_Laenge_der_Texte_jeder_Sprache()
    {
        var tooLongName = new ItemDataValidator().Validate(
            Data("Karton") with { NameEn = new string('x', ItemDefinition.NameMaxLength + 1) });
        var tooLongDescription = new ItemDataValidator().Validate(
            Data("Karton") with { DescriptionFr = new string('x', ItemDefinition.DescriptionMaxLength + 1) });
        var valid = new ItemDataValidator().Validate(
            Data("Karton") with { NameFr = "Carton", NameIt = "Cartone", NameEn = "Box", DescriptionEn = "Sturdy" });

        tooLongName.Errors.Should().Contain(failure => failure.PropertyName == nameof(ItemData.NameEn));
        tooLongDescription.Errors.Should().Contain(failure => failure.PropertyName == nameof(ItemData.DescriptionFr));
        valid.IsValid.Should().BeTrue();
    }

    // ---- Prüfung der Eingaben ----------------------------------------------

    [Fact]
    public void Pruefung_verlangt_eine_Bezeichnung()
    {
        var result = new ItemDataValidator().Validate(Data("  "));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(failure => failure.PropertyName == nameof(ItemData.Name));
    }

    [Fact]
    public void Pruefung_lehnt_negative_Betraege_und_zu_viele_Nachkommastellen_ab()
    {
        var negative = new ItemDataValidator().Validate(Data("Karton", purchasePrice: -1m));
        var precise = new ItemDataValidator().Validate(Data("Karton", purchasePrice: 1.005m));
        var valid = new ItemDataValidator().Validate(Data("Karton", purchasePrice: 1.05m));

        negative.Errors.Should().Contain(failure => failure.PropertyName == nameof(ItemData.PurchasePrice));
        precise.Errors.Should().Contain(failure => failure.PropertyName == nameof(ItemData.PurchasePrice));
        valid.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Pruefung_des_Befehls_meldet_Felder_unter_Data()
    {
        var result = new UpdateItemValidator().Validate(new UpdateItem(Guid.NewGuid(), 0, Data(string.Empty)));

        result.Errors.Should().Contain(failure => failure.PropertyName == "Data.Name");
    }
}
