using FluentAssertions;
using Helios.Modules.Item.Application.Categories;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Item.Tests.Categories;

public sealed class ItemCategoryHandlerTests
{
    private readonly InMemoryItemCategoryRepository _repository = new();

    private async Task<ItemCategory> SeedAsync(string number, string name)
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), number, name);
        await _repository.AddAsync(category);
        return category;
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateItemCategoryHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new CreateItemCategory("1", "Kartons"), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Kategorie_an_und_gibt_ihre_Id_zurueck()
    {
        var handler = new CreateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateItemCategory(" 1 ", " Kartons "), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Number.Should().Be("1");
        created.Name.Should().Be("Kartons");
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_gleiche_Bezeichnung_ohne_Ruecksicht_auf_Schreibweise_ab()
    {
        await SeedAsync("1", "Kartons");
        var handler = new CreateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateItemCategory("2", "  KARTONS "), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_dieselbe_Nummer_mehrfach()
    {
        await SeedAsync("1", "Kartons");
        var handler = new CreateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateItemCategory("1", "Kisten"), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new CreateItemCategory(new string('1', ItemCategory.NumberMaxLength + 1), "Kartons"), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.category.number_too_long");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new UpdateItemCategoryHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new UpdateItemCategory(category.Id.Value, category.Version, "2", "Kisten"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        category.Name.Should().Be("Kartons");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Kategorie()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new UpdateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new UpdateItemCategory(category.Id.Value, category.Version, "2", "Kisten"), default);

        result.IsSuccess.Should().BeTrue();
        category.Number.Should().Be("2");
        category.Name.Should().Be("Kisten");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new UpdateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new UpdateItemCategory(category.Id.Value, category.Version + 5, "2", "Kisten"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        category.Name.Should().Be("Kartons", "die Kategorie bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannter_Kategorie_meldet_nicht_gefunden()
    {
        var handler = new UpdateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new UpdateItemCategory(Guid.NewGuid(), 0, "1", "Kartons"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_darf_die_eigene_Bezeichnung_behalten_aber_keine_fremde_uebernehmen()
    {
        var cartons = await SeedAsync("1", "Kartons");
        await SeedAsync("2", "Kisten");
        var handler = new UpdateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(new UpdateItemCategory(cartons.Id.Value, cartons.Version, "1a", "kartons"), default);
        var foreign = await handler.Handle(new UpdateItemCategory(cartons.Id.Value, cartons.Version, "1a", "KISTEN"), default);

        same.IsSuccess.Should().BeTrue();
        cartons.Name.Should().Be("kartons");
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new UpdateItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateItemCategory(category.Id.Value, category.Version, "1", new string('x', ItemCategory.NameMaxLength + 1)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.category.name_too_long");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_die_Kategorie()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new DeleteItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(category);
    }

    [Fact]
    public async Task Delete_braucht_das_Loeschrecht()
    {
        var category = await SeedAsync("1", "Kartons");
        var onlyEdit = new FakeCurrentUser(ItemCategoryPermissions.View, ItemCategoryPermissions.Edit);
        var handler = new DeleteItemCategoryHandler(_repository, onlyEdit);

        var result = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_prueft_Version_und_Existenz()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new DeleteItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var stale = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version + 1), default);
        var missing = await handler.Handle(new DeleteItemCategory(Guid.NewGuid(), 0), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_wird_abgelehnt_solange_Artikel_der_Kategorie_zugeordnet_sind()
    {
        var category = await SeedAsync("1", "Kartons");
        _repository.UseCounts[category.Id] = 3;
        var handler = new DeleteItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Message.Should().Be(
            "Die Artikelkategorie ist noch 3 Artikeln zugeordnet und kann nicht gelöscht werden. "
            + "Bitte zuerst in der Maske «Artikel» eine andere Kategorie zuweisen.");
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(category);
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_nennt_einen_einzelnen_Artikel_in_der_Einzahl()
    {
        var category = await SeedAsync("1", "Kartons");
        _repository.UseCounts[category.Id] = 1;
        var handler = new DeleteItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().StartWith("Die Artikelkategorie ist noch einem Artikel zugeordnet");
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_zaehlt_nur_Artikel_der_eigenen_Kategorie_und_ist_nach_dem_Umhaengen_moeglich()
    {
        var category = await SeedAsync("1", "Kartons");
        var other = await SeedAsync("2", "Kisten");
        _repository.UseCounts[other.Id] = 2;
        _repository.UseCounts[category.Id] = 1;
        var handler = new DeleteItemCategoryHandler(_repository, FakeCurrentUser.Editor());

        var blocked = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);
        _repository.UseCounts[category.Id] = 0;
        var freed = await handler.Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);

        blocked.IsFailed.Should().BeTrue();
        freed.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(category);
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(other);
    }

    [Fact]
    public async Task Nach_dem_Loeschen_ist_die_Bezeichnung_wieder_frei()
    {
        var category = await SeedAsync("1", "Kartons");
        await new DeleteItemCategoryHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new DeleteItemCategory(category.Id.Value, category.Version), default);

        var result = await new CreateItemCategoryHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new CreateItemCategory("1", "Kartons"), default);

        result.IsSuccess.Should().BeTrue();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Bezeichnung_dann_Nummer()
    {
        await SeedAsync("3", "Kisten");
        await SeedAsync("2", "kartons");
        await SeedAsync("1", "Paletten");
        var handler = new ListItemCategoriesHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new ListItemCategories(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(category => category.Name).Should().Equal("kartons", "Kisten", "Paletten");
        result.Value[0].Number.Should().Be("2");
    }

    [Fact]
    public async Task Abfragen_brauchen_Leserecht()
    {
        var category = await SeedAsync("1", "Kartons");
        var nobody = new FakeCurrentUser();

        var list = await new ListItemCategoriesHandler(_repository, nobody).Handle(new ListItemCategories(), default);
        var get = await new GetItemCategoryHandler(_repository, nobody).Handle(new GetItemCategory(category.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        get.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Kategorie_oder_nicht_gefunden()
    {
        var category = await SeedAsync("1", "Kartons");
        var handler = new GetItemCategoryHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetItemCategory(category.Id.Value), default);
        var missing = await handler.Handle(new GetItemCategory(Guid.NewGuid()), default);

        found.Value.Should().Be(new ItemCategoryDto(category.Id.Value, "1", "Kartons", category.Version));
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_Bezeichnung_und_begrenzt_die_Laengen()
    {
        var create = new CreateItemCategoryValidator();
        create.Validate(new CreateItemCategory(null, "Kartons")).IsValid.Should().BeTrue();
        create.Validate(new CreateItemCategory("1", "")).IsValid.Should().BeFalse();
        create.Validate(new CreateItemCategory("1", "   ")).IsValid.Should().BeFalse();
        create.Validate(new CreateItemCategory("1", new string('x', ItemCategory.NameMaxLength + 1))).IsValid.Should().BeFalse();
        create.Validate(new CreateItemCategory(new string('1', ItemCategory.NumberMaxLength + 1), "Kartons")).IsValid.Should().BeFalse();

        var update = new UpdateItemCategoryValidator();
        update.Validate(new UpdateItemCategory(Guid.NewGuid(), 1, null, "Kartons")).IsValid.Should().BeTrue();
        update.Validate(new UpdateItemCategory(Guid.Empty, 1, "1", "Kartons")).IsValid.Should().BeFalse();
        update.Validate(new UpdateItemCategory(Guid.NewGuid(), 1, "1", "")).IsValid.Should().BeFalse();

        var delete = new DeleteItemCategoryValidator();
        delete.Validate(new DeleteItemCategory(Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteItemCategory(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_meldet_fehlende_Bezeichnung_beim_Feld_Name()
    {
        var failure = new CreateItemCategoryValidator().Validate(new CreateItemCategory("1", "")).Errors
            .Should().ContainSingle().Subject;

        failure.PropertyName.Should().Be("Name");
        failure.ErrorMessage.Should().Be("Die Bezeichnung ist erforderlich.");
    }
}
