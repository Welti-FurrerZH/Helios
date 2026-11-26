using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Types;

public sealed class TypeHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _company = TenantId.New();
    private readonly FixedClock _clock = new(Now);
    private readonly InMemoryTypeGroupRepository _repository;

    public TypeHandlerTests()
    {
        _repository = new InMemoryTypeGroupRepository(_company, _clock);
    }

    private StubCurrentUser UserWith(params string[] permissions) => new(_company, permissions);

    private StubCurrentUser Editor() => UserWith(TypePermissions.View, TypePermissions.Edit, TypePermissions.Delete);

    private StubCurrentUser ViewAndDelete() => UserWith(TypePermissions.View, TypePermissions.Delete);

    private StubCurrentUser ViewAndEdit() => UserWith(TypePermissions.View, TypePermissions.Edit);

    /// <summary>«Artikelgruppentyp» mit den Werten 1 «Verkauf», 2 «Dienstleistung» und 3 «Miete».</summary>
    private (TypeGroup Group, TypeValue Sales, TypeValue Service, TypeValue Rent) SeedItemGroupType()
    {
        var group = _repository.Seed(TypeGroupKeys.ItemGroupType, "Artikelgruppentyp");
        var sales = group.AddValue(TypeValueId.New(), 1, "Verkauf", null);
        var service = group.AddValue(TypeValueId.New(), 2, "Dienstleistung", "DL");
        var rent = group.AddValue(TypeValueId.New(), 3, "Miete", null);
        return (group, sales, service, rent);
    }

    // ---- Abfragen der Maske ----------------------------------------------

    [Fact]
    public async Task List_sortiert_Typen_und_Werte_nach_Beschreibung_und_laesst_Geloeschtes_weg()
    {
        var (itemGroupType, _, _, rent) = SeedItemGroupType();
        itemGroupType.RemoveValue(rent.Id, Now, "test");
        _repository.Seed(1015, "anrede");
        _repository.Seed(1152, "Kontoart").MarkDeleted(Now, "test");
        _repository.Seed(1072, "Mengeneinheit", inCompany: TenantId.New());
        var handler = new ListTypeGroupsHandler(_repository, Editor());

        var result = await handler.Handle(new ListTypeGroups(), default);

        result.IsSuccess.Should().BeTrue();
        // Die Sortierung achtet nicht auf Gross- und Kleinschreibung.
        result.Value.Select(group => group.Name).Should().Equal("anrede", "Artikelgruppentyp");
        var listed = result.Value[1];
        listed.Id.Should().Be(itemGroupType.Id.Value);
        listed.Key.Should().Be(1078);
        listed.Values.Select(value => value.Name).Should().Equal("Dienstleistung", "Verkauf");
        listed.Values.Select(value => value.Number).Should().Equal(2, 1);
        listed.Values[0].Abbreviation.Should().Be("DL");
        listed.NextNumber.Should().Be(4, "die Nummer des gelöschten Werts bleibt belegt");
    }

    [Fact]
    public async Task Get_liefert_Typ_mit_Werten_und_Texten_weiterer_Sprachen_oder_nicht_gefunden()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        group.SetValueTranslation(sales.Id, "en-GB", "Sales");
        var handler = new GetTypeGroupHandler(_repository, Editor());

        var found = await handler.Handle(new GetTypeGroup(group.Id.Value), default);
        var missing = await handler.Handle(new GetTypeGroup(Guid.NewGuid()), default);

        found.IsSuccess.Should().BeTrue();
        found.Value.Name.Should().Be("Artikelgruppentyp");
        found.Value.Version.Should().Be(group.Version);
        found.Value.Values.Should().HaveCount(3);
        var salesDto = found.Value.Values.Single(value => value.Id == sales.Id.Value);
        salesDto.Translations["en-GB"].Should().Be("Sales");
        salesDto.Version.Should().Be(sales.Version);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Get_findet_Typen_anderer_Firmen_und_geloeschte_Typen_nicht()
    {
        var elsewhere = _repository.Seed(1072, "Mengeneinheit", inCompany: TenantId.New());
        var deleted = _repository.Seed(1152, "Kontoart");
        deleted.MarkDeleted(Now, "test");
        var handler = new GetTypeGroupHandler(_repository, Editor());

        var other = await handler.Handle(new GetTypeGroup(elsewhere.Id.Value), default);
        var gone = await handler.Handle(new GetTypeGroup(deleted.Id.Value), default);

        other.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var (group, _, _, _) = SeedItemGroupType();
        var withoutView = UserWith(TypePermissions.Edit, TypePermissions.Delete);

        var list = await new ListTypeGroupsHandler(_repository, withoutView).Handle(new ListTypeGroups(), default);
        var single = await new GetTypeGroupHandler(_repository, withoutView).Handle(new GetTypeGroup(group.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Werte für andere Masken -----------------------------------------

    [Fact]
    public async Task ListTypeValues_liefert_die_aktiven_Werte_nach_Beschreibung_ohne_Recht_auf_die_Maske()
    {
        var (group, _, _, rent) = SeedItemGroupType();
        group.RemoveValue(rent.Id, Now, "test");
        var handler = new ListTypeValuesHandler(_repository, UserWith());

        var result = await handler.Handle(new ListTypeValues(TypeGroupKeys.ItemGroupType), default);

        result.IsSuccess.Should().BeTrue("Auswahllisten setzen nur eine Anmeldung voraus");
        result.Value.Select(value => (value.Number, value.Name, value.Abbreviation, value.IsDeleted))
            .Should().Equal((2, "Dienstleistung", "DL", false), (1, "Verkauf", string.Empty, false));
    }

    [Fact]
    public async Task ListTypeValues_sortiert_auf_Wunsch_nach_Nummer_und_liefert_auf_Wunsch_Geloeschte()
    {
        var (group, _, _, rent) = SeedItemGroupType();
        group.RemoveValue(rent.Id, Now, "test");
        var handler = new ListTypeValuesHandler(_repository, UserWith());

        var result = await handler.Handle(
            new ListTypeValues(TypeGroupKeys.ItemGroupType, Order: TypeValueOrder.Number, IncludeDeleted: true), default);

        result.Value.Select(value => value.Number).Should().Equal(1, 2, 3);
        result.Value.Select(value => value.IsDeleted).Should().Equal(false, false, true);
        result.Value[2].Id.Should().Be(rent.Id.Value);
    }

    [Fact]
    public async Task ListTypeValues_liefert_die_Beschreibung_in_der_verlangten_Sprache_sonst_Deutsch()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        group.SetValueTranslation(sales.Id, "en-GB", "Sales");
        var handler = new ListTypeValuesHandler(_repository, UserWith());

        var result = await handler.Handle(
            new ListTypeValues(TypeGroupKeys.ItemGroupType, Language: "en", Order: TypeValueOrder.Number), default);

        result.Value.Select(value => value.Name).Should().Equal("Sales", "Dienstleistung", "Miete");
    }

    [Fact]
    public async Task ListTypeValues_meldet_unbekannten_Schluessel_und_Typen_anderer_Firmen_als_nicht_gefunden()
    {
        _repository.Seed(1072, "Mengeneinheit", inCompany: TenantId.New());
        var handler = new ListTypeValuesHandler(_repository, UserWith());

        var unknown = await handler.Handle(new ListTypeValues(1), default);
        var elsewhere = await handler.Handle(new ListTypeValues(1072), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        elsewhere.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task ListTypeValues_ohne_Anmeldung_wird_abgelehnt()
    {
        SeedItemGroupType();
        var handler = new ListTypeValuesHandler(_repository, new AnonymousUser());

        var result = await handler.Handle(new ListTypeValues(TypeGroupKeys.ItemGroupType), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public void ListTypeValues_prueft_Schluessel_Sprachcode_und_Reihenfolge()
    {
        var validator = new ListTypeValuesValidator();

        validator.Validate(new ListTypeValues(1078, "en-GB", TypeValueOrder.Number, true)).IsValid.Should().BeTrue();
        validator.Validate(new ListTypeValues(1078)).IsValid.Should().BeTrue();
        validator.Validate(new ListTypeValues(0)).IsValid.Should().BeFalse();
        validator.Validate(new ListTypeValues(1078, new string('x', TypeValue.LanguageMaxLength + 1))).IsValid.Should().BeFalse();
        validator.Validate(new ListTypeValues(1078, Order: (TypeValueOrder)7)).IsValid.Should().BeFalse();
    }

    // ---- Typ anlegen -----------------------------------------------------

    [Fact]
    public async Task CreateGroup_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateTypeGroupHandler(_repository, ViewAndDelete());

        var result = await handler.Handle(new CreateTypeGroup("Lieferart"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateGroup_legt_Typ_ohne_Werte_mit_neuem_Schluessel_an()
    {
        SeedItemGroupType();
        var handler = new CreateTypeGroupHandler(_repository, Editor());

        var result = await handler.Handle(new CreateTypeGroup("  Lieferart "), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.Rows.Single(group => group.Id.Value == result.Value);
        created.Name.Should().Be("Lieferart");
        created.Key.Should().Be(TypeGroup.FirstNewKey, "neue Schlüssel liegen über den Schlüsseln des Altsystems");
        created.LegacyId.Should().BeNull();
        created.TenantId.Should().Be(_company.Value);
        created.Values.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateGroup_vergibt_den_Schluessel_eines_geloeschten_Typs_nicht_neu()
    {
        _repository.Seed(TypeGroup.FirstNewKey, "Lieferart").MarkDeleted(Now, "test");
        _repository.Seed(TypeGroup.FirstNewKey + 50, "Fremd", inCompany: TenantId.New());
        var handler = new CreateTypeGroupHandler(_repository, Editor());

        var result = await handler.Handle(new CreateTypeGroup("Lieferart"), default);

        result.IsSuccess.Should().BeTrue("die Beschreibung eines gelöschten Typs ist wieder frei");
        _repository.Rows.Single(group => group.Id.Value == result.Value).Key.Should().Be(TypeGroup.FirstNewKey + 1);
    }

    [Fact]
    public async Task CreateGroup_lehnt_vorhandene_Beschreibung_ab_ohne_auf_Gross_und_Kleinschreibung_zu_achten()
    {
        SeedItemGroupType();
        var handler = new CreateTypeGroupHandler(_repository, Editor());

        var result = await handler.Handle(new CreateTypeGroup(" ARTIKELGRUPPENTYP "), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateGroup_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateTypeGroupHandler(_repository, Editor());

        var result = await handler.Handle(new CreateTypeGroup(new string('a', TypeGroup.NameMaxLength + 1)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.type.name_invalid");
        _repository.Rows.Should().BeEmpty();
    }

    // ---- Typ ändern ------------------------------------------------------

    [Fact]
    public async Task UpdateGroup_aendert_die_Beschreibung_Schluessel_und_Werte_bleiben()
    {
        var (group, _, _, _) = SeedItemGroupType();
        var handler = new UpdateTypeGroupHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateTypeGroup(group.Id.Value, group.Version, " Artikelgruppenart "), default);

        result.IsSuccess.Should().BeTrue();
        group.Name.Should().Be("Artikelgruppenart");
        group.Key.Should().Be(TypeGroupKeys.ItemGroupType);
        group.Values.Should().HaveCount(3);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateGroup_darf_die_eigene_Beschreibung_behalten_aber_nicht_die_eines_anderen_Typs_annehmen()
    {
        var (group, _, _, _) = SeedItemGroupType();
        _repository.Seed(1152, "Kontoart");
        var handler = new UpdateTypeGroupHandler(_repository, Editor());

        var same = await handler.Handle(new UpdateTypeGroup(group.Id.Value, group.Version, "ARTIKELGRUPPENTYP"), default);
        var taken = await handler.Handle(new UpdateTypeGroup(group.Id.Value, group.Version, "kontoart"), default);

        same.IsSuccess.Should().BeTrue();
        taken.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        group.Name.Should().Be("ARTIKELGRUPPENTYP");
    }

    [Fact]
    public async Task UpdateGroup_prueft_Recht_Version_und_Vorhandensein()
    {
        var (group, _, _, _) = SeedItemGroupType();

        var forbidden = await new UpdateTypeGroupHandler(_repository, ViewAndDelete())
            .Handle(new UpdateTypeGroup(group.Id.Value, group.Version, "Neu"), default);
        var outdated = await new UpdateTypeGroupHandler(_repository, Editor())
            .Handle(new UpdateTypeGroup(group.Id.Value, group.Version + 5, "Neu"), default);
        var missing = await new UpdateTypeGroupHandler(_repository, Editor())
            .Handle(new UpdateTypeGroup(Guid.NewGuid(), 0, "Neu"), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        group.Name.Should().Be("Artikelgruppentyp", "der Typ bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    // ---- Typ löschen -----------------------------------------------------

    [Fact]
    public async Task DeleteGroup_loescht_Typ_und_Werte_logisch()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        var handler = new DeleteTypeGroupHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new DeleteTypeGroup(group.Id.Value, group.Version), default);

        result.IsSuccess.Should().BeTrue();
        group.IsDeleted.Should().BeTrue();
        group.DeletedAt.Should().Be(Now);
        group.DeletedBy.Should().Be(InMemoryTypeGroupRepository.Actor);
        group.ActiveValues.Should().BeEmpty();
        sales.DeletedAt.Should().Be(Now);
        sales.DeletedBy.Should().Be("a.admin");
        _repository.Rows.Should().ContainSingle("die Zeile bleibt als Historie erhalten");
    }

    [Fact]
    public async Task DeleteGroup_prueft_Loeschrecht_Version_und_Vorhandensein()
    {
        var (group, _, _, _) = SeedItemGroupType();

        var forbidden = await new DeleteTypeGroupHandler(_repository, ViewAndEdit(), _clock)
            .Handle(new DeleteTypeGroup(group.Id.Value, group.Version), default);
        var outdated = await new DeleteTypeGroupHandler(_repository, Editor(), _clock)
            .Handle(new DeleteTypeGroup(group.Id.Value, group.Version + 1), default);
        var missing = await new DeleteTypeGroupHandler(_repository, Editor(), _clock)
            .Handle(new DeleteTypeGroup(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        group.IsDeleted.Should().BeFalse();
        group.ActiveValues.Should().HaveCount(3);
    }

    // ---- Wert hinzufügen -------------------------------------------------

    [Fact]
    public async Task AddValue_ohne_Nummer_vergibt_die_naechste_freie()
    {
        var (group, _, _, rent) = SeedItemGroupType();
        group.RemoveValue(rent.Id, Now, "test");
        var handler = new AddTypeValueHandler(_repository, Editor());

        var result = await handler.Handle(new AddTypeValue(group.Id.Value, null, " Gebühren ", " GEB "), default);

        result.IsSuccess.Should().BeTrue();
        var added = group.Values.Single(value => value.Id.Value == result.Value);
        added.Number.Should().Be(4, "die Nummer 3 des gelöschten Werts wird nicht neu vergeben");
        added.Name.Should().Be("Gebühren");
        added.Abbreviation.Should().Be("GEB");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task AddValue_mit_Nummer_uebernimmt_sie_und_lehnt_eine_vergebene_ab()
    {
        var (group, _, _, _) = SeedItemGroupType();
        var handler = new AddTypeValueHandler(_repository, Editor());

        var free = await handler.Handle(new AddTypeValue(group.Id.Value, 10, "Hilfsmaterial", null), default);
        var taken = await handler.Handle(new AddTypeValue(group.Id.Value, 2, "Lohnart", null), default);

        free.IsSuccess.Should().BeTrue();
        group.Values.Single(value => value.Id.Value == free.Value).Number.Should().Be(10);
        var error = taken.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TypeRules.ValueNumberTaken);
        group.Values.Should().HaveCount(4);
    }

    [Fact]
    public async Task AddValue_prueft_Recht_und_Vorhandensein_des_Typs()
    {
        var (group, _, _, _) = SeedItemGroupType();
        var elsewhere = _repository.Seed(1072, "Mengeneinheit", inCompany: TenantId.New());

        var forbidden = await new AddTypeValueHandler(_repository, ViewAndDelete())
            .Handle(new AddTypeValue(group.Id.Value, null, "Gebühren", null), default);
        var missing = await new AddTypeValueHandler(_repository, Editor())
            .Handle(new AddTypeValue(elsewhere.Id.Value, null, "Stk.", null), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        group.Values.Should().HaveCount(3);
        elsewhere.Values.Should().BeEmpty();
    }

    [Fact]
    public void AddValue_Pruefung_verlangt_Beschreibung_und_eine_Nummer_ab_0()
    {
        var validator = new AddTypeValueValidator();
        var groupId = Guid.NewGuid();

        validator.Validate(new AddTypeValue(groupId, null, "Gebühren", null)).IsValid.Should().BeTrue();
        validator.Validate(new AddTypeValue(groupId, 0, "Keine", "K")).IsValid.Should().BeTrue();
        validator.Validate(new AddTypeValue(groupId, -1, "Gebühren", null)).IsValid.Should().BeFalse();
        validator.Validate(new AddTypeValue(groupId, 1, " ", null)).IsValid.Should().BeFalse();
        validator.Validate(new AddTypeValue(groupId, 1, "Gebühren", new string('x', TypeValue.AbbreviationMaxLength + 1)))
            .IsValid.Should().BeFalse();
        validator.Validate(new AddTypeValue(Guid.Empty, 1, "Gebühren", null)).IsValid.Should().BeFalse();
    }

    // ---- Wert ändern -----------------------------------------------------

    [Fact]
    public async Task UpdateValue_aendert_Beschreibung_und_Abkuerzung_Nummer_und_weitere_Sprachen_bleiben()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        group.SetValueTranslation(sales.Id, "en-GB", "Sales");
        var handler = new UpdateTypeValueHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateTypeValue(group.Id.Value, sales.Id.Value, sales.Version, " Handel ", " HA "), default);

        result.IsSuccess.Should().BeTrue();
        sales.Name.Should().Be("Handel");
        sales.Abbreviation.Should().Be("HA");
        sales.Number.Should().Be(1);
        sales.Translations["en-GB"].Should().Be("Sales");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateValue_prueft_Recht_Version_und_Vorhandensein()
    {
        var (group, sales, _, rent) = SeedItemGroupType();
        group.RemoveValue(rent.Id, Now, "test");
        var handler = new UpdateTypeValueHandler(_repository, Editor());

        var forbidden = await new UpdateTypeValueHandler(_repository, ViewAndDelete())
            .Handle(new UpdateTypeValue(group.Id.Value, sales.Id.Value, sales.Version, "Handel", null), default);
        var outdated = await handler.Handle(
            new UpdateTypeValue(group.Id.Value, sales.Id.Value, sales.Version + 1, "Handel", null), default);
        var deleted = await handler.Handle(
            new UpdateTypeValue(group.Id.Value, rent.Id.Value, rent.Version, "Vermietung", null), default);
        var unknownGroup = await handler.Handle(
            new UpdateTypeValue(Guid.NewGuid(), sales.Id.Value, sales.Version, "Handel", null), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        sales.Name.Should().Be("Verkauf");
        rent.Name.Should().Be("Miete");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task UpdateValue_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        var handler = new UpdateTypeValueHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateTypeValue(group.Id.Value, sales.Id.Value, sales.Version, new string('a', TypeValue.NameMaxLength + 1), null),
            default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.type.value_name_invalid");
        sales.Name.Should().Be("Verkauf");
    }

    // ---- Wert löschen ----------------------------------------------------

    [Fact]
    public async Task DeleteValue_loescht_den_Wert_logisch_und_laesst_die_uebrigen_stehen()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        var handler = new DeleteTypeValueHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new DeleteTypeValue(group.Id.Value, sales.Id.Value, sales.Version), default);

        result.IsSuccess.Should().BeTrue();
        sales.IsDeleted.Should().BeTrue();
        sales.DeletedAt.Should().Be(Now);
        sales.DeletedBy.Should().Be("a.admin");
        group.IsDeleted.Should().BeFalse();
        group.ActiveValues.Select(value => value.Number).Should().Equal(2, 3);
        group.Values.Should().HaveCount(3, "der gelöschte Wert bleibt als Historie erhalten");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task DeleteValue_prueft_Loeschrecht_Version_und_Vorhandensein()
    {
        var (group, sales, _, _) = SeedItemGroupType();
        var handler = new DeleteTypeValueHandler(_repository, Editor(), _clock);

        var forbidden = await new DeleteTypeValueHandler(_repository, ViewAndEdit(), _clock)
            .Handle(new DeleteTypeValue(group.Id.Value, sales.Id.Value, sales.Version), default);
        var outdated = await handler.Handle(new DeleteTypeValue(group.Id.Value, sales.Id.Value, sales.Version + 1), default);
        var unknownValue = await handler.Handle(new DeleteTypeValue(group.Id.Value, Guid.NewGuid(), 0), default);
        var unknownGroup = await handler.Handle(new DeleteTypeValue(Guid.NewGuid(), sales.Id.Value, sales.Version), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknownValue.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        sales.IsDeleted.Should().BeFalse();
        _repository.Updates.Should().Be(0);
    }

    /// <summary>Anfrage ohne Anmeldung.</summary>
    private sealed class AnonymousUser : ICurrentUser
    {
        public UserId? Id => null;

        public string? UserName => null;

        public TenantId? TenantId => null;

        public bool IsAuthenticated => false;

        public IReadOnlyCollection<string> Permissions => [];

        public bool HasPermission(string permission) => false;
    }
}
