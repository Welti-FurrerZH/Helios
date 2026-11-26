using FluentAssertions;
using Helios.Modules.Item.Application.Groups;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Item.Tests.Groups;

public sealed class ItemGroupHandlerTests
{
    private const int Sale = 1;
    private const int Rent = 3;

    private readonly InMemoryItemGroupRepository _repository = new();

    private async Task<ItemGroup> SeedAsync(int typeNumber, string number, string name, int sortOrder = 0, bool isWarehouseRent = false)
    {
        var group = ItemGroup.Create(ItemGroupId.New(), typeNumber, number, name, sortOrder, false, false, isWarehouseRent);
        await _repository.AddAsync(group);
        return group;
    }

    private static CreateItemGroup NewGroup(int typeNumber, string? number, string name) =>
        new(typeNumber, number, name, 0, false, false, false);

    private static UpdateItemGroup Changed(ItemGroup group, uint version, int typeNumber, string? number, string name) =>
        new(group.Id.Value, version, typeNumber, number, name, group.SortOrder, group.IsOrderable, group.IsAccessories, group.IsWarehouseRent);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateItemGroupHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(NewGroup(Sale, "1", "Kartons"), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Gruppe_an_und_gibt_ihre_Id_zurueck()
    {
        var handler = new CreateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new CreateItemGroup(Rent, " 30 ", " Mietmaterial ", 7, true, false, true), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.TypeNumber.Should().Be(Rent);
        created.Number.Should().Be("30");
        created.Name.Should().Be("Mietmaterial");
        created.SortOrder.Should().Be(7);
        created.IsOrderable.Should().BeTrue();
        created.IsAccessories.Should().BeFalse();
        created.IsWarehouseRent.Should().BeTrue();
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_gleiche_Beschreibung_im_selben_Typ_ohne_Ruecksicht_auf_Schreibweise_ab()
    {
        await SeedAsync(Sale, "1", "Kartons");
        var handler = new CreateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(NewGroup(Sale, "2", "  KARTONS "), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_dieselbe_Beschreibung_in_einem_anderen_Typ_und_dieselbe_Nummer_mehrfach()
    {
        await SeedAsync(Sale, "1", "Kartons");
        var handler = new CreateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var otherType = await handler.Handle(NewGroup(Rent, "1", "Kartons"), default);
        var sameNumber = await handler.Handle(NewGroup(Sale, "1", "Kisten"), default);

        otherType.IsSuccess.Should().BeTrue();
        sameNumber.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(3);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var tooLong = await handler.Handle(NewGroup(Sale, new string('1', ItemGroup.NumberMaxLength + 1), "Kartons"), default);
        var negative = await handler.Handle(NewGroup(-1, "1", "Kartons"), default);

        var error = tooLong.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.group.number_too_long");
        error = negative.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.group.type_negative");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(Changed(group, group.Version, Sale, "2", "Kisten"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        group.Name.Should().Be("Kartons");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_alle_Angaben()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateItemGroup(group.Id.Value, group.Version, Rent, "2", "Kisten", 4, true, true, true), default);

        result.IsSuccess.Should().BeTrue();
        group.TypeNumber.Should().Be(Rent);
        group.Number.Should().Be("2");
        group.Name.Should().Be("Kisten");
        group.SortOrder.Should().Be(4);
        group.IsOrderable.Should().BeTrue();
        group.IsAccessories.Should().BeTrue();
        group.IsWarehouseRent.Should().BeTrue();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(Changed(group, group.Version + 5, Sale, "2", "Kisten"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        group.Name.Should().Be("Kartons", "die Gruppe bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannter_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            new UpdateItemGroup(Guid.NewGuid(), 0, Sale, "1", "Kartons", 0, false, false, false), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_darf_die_eigene_Beschreibung_behalten_aber_keine_fremde_desselben_Typs_uebernehmen()
    {
        var cartons = await SeedAsync(Sale, "1", "Kartons");
        await SeedAsync(Sale, "2", "Kisten");
        await SeedAsync(Rent, "3", "Paletten");
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(Changed(cartons, cartons.Version, Sale, "1a", "kartons"), default);
        var foreign = await handler.Handle(Changed(cartons, cartons.Version, Sale, "1a", "KISTEN"), default);
        var otherType = await handler.Handle(Changed(cartons, cartons.Version, Sale, "1a", "Paletten"), default);

        same.IsSuccess.Should().BeTrue();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        otherType.IsSuccess.Should().BeTrue("dieselbe Beschreibung darf es in einem anderen Typ geben");
        cartons.Name.Should().Be("Paletten");
    }

    [Fact]
    public async Task Update_in_einen_Typ_mit_gleich_benannter_Gruppe_wird_abgelehnt()
    {
        var sale = await SeedAsync(Sale, "1", "Kartons");
        await SeedAsync(Rent, "2", "Kartons");
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(Changed(sale, sale.Version, Rent, "1", "Kartons"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        sale.TypeNumber.Should().Be(Sale);
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var handler = new UpdateItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            Changed(group, group.Version, Sale, "1", new string('x', ItemGroup.NameMaxLength + 1)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("item.group.name_too_long");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_die_Gruppe()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var handler = new DeleteItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(group);
    }

    [Fact]
    public async Task Delete_braucht_das_Loeschrecht()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var onlyEdit = new FakeCurrentUser(ItemGroupPermissions.View, ItemGroupPermissions.Edit);
        var handler = new DeleteItemGroupHandler(_repository, onlyEdit);

        var result = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_prueft_Version_und_Existenz()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var handler = new DeleteItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var stale = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version + 1), default);
        var missing = await handler.Handle(new DeleteItemGroup(Guid.NewGuid(), 0), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_wird_abgelehnt_solange_Artikel_der_Gruppe_zugeordnet_sind()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        _repository.UseCounts[group.Id] = 3;
        var handler = new DeleteItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Message.Should().Be(
            "Die Artikelgruppe ist noch 3 Artikeln zugeordnet und kann nicht gelöscht werden. "
            + "Bitte zuerst in der Maske «Artikel» eine andere Gruppe zuweisen.");
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(group);
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_nennt_einen_einzelnen_Artikel_in_der_Einzahl()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        _repository.UseCounts[group.Id] = 1;
        var handler = new DeleteItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().StartWith("Die Artikelgruppe ist noch einem Artikel zugeordnet");
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_zaehlt_nur_Artikel_der_eigenen_Gruppe_und_ist_nach_dem_Umhaengen_moeglich()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var other = await SeedAsync(Sale, "2", "Kisten");
        _repository.UseCounts[other.Id] = 2;
        _repository.UseCounts[group.Id] = 1;
        var handler = new DeleteItemGroupHandler(_repository, FakeCurrentUser.Editor());

        var blocked = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);
        _repository.UseCounts[group.Id] = 0;
        var freed = await handler.Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);

        blocked.IsFailed.Should().BeTrue();
        freed.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(group);
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(other);
    }

    [Fact]
    public async Task Nach_dem_Loeschen_ist_die_Beschreibung_wieder_frei()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        await new DeleteItemGroupHandler(_repository, FakeCurrentUser.Editor())
            .Handle(new DeleteItemGroup(group.Id.Value, group.Version), default);

        var result = await new CreateItemGroupHandler(_repository, FakeCurrentUser.Editor())
            .Handle(NewGroup(Sale, "1", "Kartons"), default);

        result.IsSuccess.Should().BeTrue();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Sortierung_dann_Beschreibung()
    {
        await SeedAsync(Sale, "3", "Kisten", sortOrder: 2);
        await SeedAsync(Sale, "2", "kartons", sortOrder: 2);
        await SeedAsync(Rent, "1", "Paletten", sortOrder: 1);
        var handler = new ListItemGroupsHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new ListItemGroups(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name).Should().Equal("Paletten", "kartons", "Kisten");
    }

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var group = await SeedAsync(Sale, "1", "Kartons");
        var nobody = new FakeCurrentUser();

        var list = await new ListItemGroupsHandler(_repository, nobody).Handle(new ListItemGroups(), default);
        var get = await new GetItemGroupHandler(_repository, nobody).Handle(new GetItemGroup(group.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        get.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Gruppe_oder_nicht_gefunden()
    {
        var group = await SeedAsync(Rent, "1", "Kartons", sortOrder: 3, isWarehouseRent: true);
        var handler = new GetItemGroupHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetItemGroup(group.Id.Value), default);
        var missing = await handler.Handle(new GetItemGroup(Guid.NewGuid()), default);

        found.Value.Should().Be(new ItemGroupDto(group.Id.Value, Rent, "1", "Kartons", 3, false, false, true, group.Version));
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Auswahlliste für andere Masken ------------------------------------

    [Fact]
    public async Task Options_braucht_nur_eine_Anmeldung_und_sortiert_wie_die_Liste()
    {
        await SeedAsync(Sale, "3", "Kisten", sortOrder: 2);
        var pallets = await SeedAsync(Rent, "1", "Paletten", sortOrder: 1, isWarehouseRent: true);
        var handler = new ListItemGroupOptionsHandler(_repository, new FakeCurrentUser());

        var result = await handler.Handle(new ListItemGroupOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(option => option.Name).Should().Equal("Paletten", "Kisten");
        result.Value[0].Should().Be(new ItemGroupOptionDto(pallets.Id.Value, Rent, "1", "Paletten", 1, false, false, true));
    }

    [Fact]
    public async Task Options_schraenkt_auf_einen_Typ_ein()
    {
        await SeedAsync(Sale, "3", "Kisten");
        await SeedAsync(Rent, "1", "Paletten");
        var handler = new ListItemGroupOptionsHandler(_repository, new FakeCurrentUser());

        var rent = await handler.Handle(new ListItemGroupOptions(Rent), default);
        var unknown = await handler.Handle(new ListItemGroupOptions(99), default);

        rent.Value.Select(option => option.Name).Should().Equal("Paletten");
        unknown.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_wird_abgelehnt()
    {
        await SeedAsync(Sale, "3", "Kisten");
        var handler = new ListItemGroupOptionsHandler(_repository, FakeCurrentUser.Anonymous());

        var result = await handler.Handle(new ListItemGroupOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_Beschreibung_begrenzt_die_Laengen_und_lehnt_negativen_Typ_ab()
    {
        var create = new CreateItemGroupValidator();
        create.Validate(NewGroup(0, null, "Kartons")).IsValid.Should().BeTrue();
        create.Validate(NewGroup(Sale, "1", "")).IsValid.Should().BeFalse();
        create.Validate(NewGroup(Sale, "1", "   ")).IsValid.Should().BeFalse();
        create.Validate(NewGroup(Sale, "1", new string('x', ItemGroup.NameMaxLength + 1))).IsValid.Should().BeFalse();
        create.Validate(NewGroup(Sale, new string('1', ItemGroup.NumberMaxLength + 1), "Kartons")).IsValid.Should().BeFalse();
        create.Validate(NewGroup(-1, "1", "Kartons")).IsValid.Should().BeFalse();

        var update = new UpdateItemGroupValidator();
        update.Validate(new UpdateItemGroup(Guid.NewGuid(), 1, 0, null, "Kartons", -5, false, false, false)).IsValid.Should().BeTrue();
        update.Validate(new UpdateItemGroup(Guid.Empty, 1, Sale, "1", "Kartons", 0, false, false, false)).IsValid.Should().BeFalse();
        update.Validate(new UpdateItemGroup(Guid.NewGuid(), 1, Sale, "1", "", 0, false, false, false)).IsValid.Should().BeFalse();
        update.Validate(new UpdateItemGroup(Guid.NewGuid(), 1, -1, "1", "Kartons", 0, false, false, false)).IsValid.Should().BeFalse();

        var delete = new DeleteItemGroupValidator();
        delete.Validate(new DeleteItemGroup(Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteItemGroup(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_meldet_Fehler_beim_betroffenen_Feld()
    {
        var name = new CreateItemGroupValidator().Validate(NewGroup(Sale, "1", "")).Errors.Should().ContainSingle().Subject;
        var type = new CreateItemGroupValidator().Validate(NewGroup(-1, "1", "Kartons")).Errors.Should().ContainSingle().Subject;

        name.PropertyName.Should().Be("Name");
        name.ErrorMessage.Should().Be("Die Beschreibung ist erforderlich.");
        type.PropertyName.Should().Be("TypeNumber");
        type.ErrorMessage.Should().Be("Der Typ darf nicht negativ sein.");
    }
}
