using FluentAssertions;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Errors;
using InMemoryCountryRepository = Helios.Modules.Address.Tests.Countries.InMemoryCountryRepository;
using InMemoryFilterTermGroupRepository = Helios.Modules.Address.Tests.FilterTerms.InMemoryFilterTermGroupRepository;
using InMemorySalutationRepository = Helios.Modules.Address.Tests.Salutations.InMemorySalutationRepository;

namespace Helios.Modules.Address.Tests.Addresses;

public sealed class AddressHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAddressEntryRepository _repository = new();
    private readonly InMemorySalutationRepository _salutations = new();
    private readonly InMemoryCountryRepository _countries = new();
    private readonly InMemoryFilterTermGroupRepository _filterTerms = new();
    private readonly AddressTestClock _clock = new(Now);

    private CreateAddressHandler CreateHandler(AddressTestUser? user = null) =>
        new(_repository, _salutations, _countries, _filterTerms, user ?? AddressTestUser.Editor(), _clock);

    private UpdateAddressHandler UpdateHandler(AddressTestUser? user = null) =>
        new(_repository, _salutations, _countries, _filterTerms, user ?? AddressTestUser.Editor(), _clock);

    private static AddressInput Input(string name = "Muster AG", params AddressContactInput[] contacts) =>
        new() { Name = name, City = "Zürich", IsActive = true, Contacts = contacts };

    private static ValidationError SingleValidationError(FluentResults.ResultBase result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Subject;

    // ---- Liste -----------------------------------------------------------

    [Fact]
    public async Task List_ohne_Berechtigung_wird_abgelehnt()
    {
        _repository.Seed(1, "Muster AG");
        var handler = new ListAddressesHandler(_repository, AddressTestUser.With(AddressPermissions.Edit));

        var result = await handler.Handle(new ListAddresses(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_blaettert_sortiert_nach_Name_und_laesst_Geloeschte_weg()
    {
        _repository.Seed(1, "Cäsar");
        _repository.Seed(2, "Anton");
        _repository.Seed(3, "Berta");
        _repository.Remove(_repository.Seed(4, "Aaron"));
        var handler = new ListAddressesHandler(_repository, AddressTestUser.With(AddressPermissions.View));

        var first = await handler.Handle(new ListAddresses { Page = 1, PageSize = 2 }, default);
        var second = await handler.Handle(new ListAddresses { Page = 2, PageSize = 2 }, default);

        first.IsSuccess.Should().BeTrue();
        first.Value.Items.Select(item => item.Name).Should().Equal("Anton", "Berta");
        first.Value.TotalCount.Should().Be(3);
        first.Value.TotalPages.Should().Be(2);
        second.Value.Items.Select(item => item.Name).Should().Equal("Cäsar");
    }

    [Fact]
    public async Task List_sucht_nach_Woertern_und_Adressnummer()
    {
        _repository.Seed(10, "Muster", "Anna", "Zürich");
        _repository.Seed(11, "Muster", "Bruno", "Bern");
        _repository.Seed(12, "Keller", "Carla", "Zürich");
        var handler = new ListAddressesHandler(_repository, AddressTestUser.With(AddressPermissions.View));

        var byWords = await handler.Handle(new ListAddresses { Search = "muster zür" }, default);
        var byNumber = await handler.Handle(new ListAddresses { Search = "12" }, default);

        byWords.Value.Items.Should().ContainSingle().Which.Number.Should().Be(10);
        byNumber.Value.Items.Should().ContainSingle().Which.Name.Should().Be("Keller");
    }

    [Fact]
    public async Task List_gibt_Filter_an_die_Suche_weiter_und_begrenzt_die_Seitengroesse()
    {
        var category = Guid.NewGuid();
        var excluded = Guid.NewGuid();
        var handler = new ListAddressesHandler(_repository, AddressTestUser.With(AddressPermissions.View));

        var result = await handler.Handle(
            new ListAddresses
            {
                City = "Bern",
                CategoryTermIds = [category],
                ExcludedCategoryTermIds = [excluded],
                IsActive = true,
                Page = 0,
                PageSize = 100000,
            },
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Page.Should().Be(1);
        result.Value.PageSize.Should().Be(200);
        _repository.LastCriteria!.City.Should().Be("Bern");
        _repository.LastCriteria.AnyCategoryTermIds.Should().Equal(category);
        _repository.LastCriteria.NoCategoryTermIds.Should().Equal(excluded);
        _repository.LastCriteria.IsActive.Should().BeTrue();
    }

    // ---- Einzelabruf -----------------------------------------------------

    [Fact]
    public async Task Get_liefert_die_Adresse_mit_ihren_nicht_geloeschten_Kontaktpersonen()
    {
        var address = _repository.Seed(7, "Muster AG", city: "Zürich");
        address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Zwei", IsActive = true });
        var removed = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Weg" });
        address.RemoveContact(removed.Id, Now, "anna");
        var handler = new GetAddressHandler(_repository, AddressTestUser.With(AddressPermissions.View));

        var result = await handler.Handle(new GetAddress(address.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be(7);
        result.Value.City.Should().Be("Zürich");
        result.Value.Version.Should().Be(address.Version);
        result.Value.Contacts.Should().ContainSingle().Which.Name.Should().Be("Zwei");
    }

    [Fact]
    public async Task Get_ohne_Berechtigung_wird_abgelehnt()
    {
        var address = _repository.Seed(1, "Muster AG");
        var handler = new GetAddressHandler(_repository, AddressTestUser.With());

        var result = await handler.Handle(new GetAddress(address.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_einer_geloeschten_Adresse_meldet_nicht_gefunden()
    {
        var address = _repository.Seed(1, "Muster AG");
        _repository.Remove(address);
        var handler = new GetAddressHandler(_repository, AddressTestUser.With(AddressPermissions.View));

        var result = await handler.Handle(new GetAddress(address.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Auswahl für andere Masken ---------------------------------------

    [Fact]
    public async Task Optionen_verlangen_nur_eine_Anmeldung()
    {
        _repository.Seed(1, "Muster AG");
        var signedIn = new SearchAddressOptionsHandler(_repository, AddressTestUser.With());
        var anonymous = new SearchAddressOptionsHandler(_repository, AddressTestUser.Anonymous());

        (await signedIn.Handle(new SearchAddressOptions(), default)).Value.Should().ContainSingle();
        (await anonymous.Handle(new SearchAddressOptions(), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Optionen_liefern_nur_aktive_Adressen_der_verlangten_Rolle_und_begrenzen_die_Anzahl()
    {
        _repository.Seed(1, "Agent aktiv", configure: data => data.IsAgent = true, legacyId: 501);
        _repository.Seed(2, "Agent inaktiv", configure: data => { data.IsAgent = true; data.IsActive = false; });
        _repository.Seed(3, "Kein Agent");
        var handler = new SearchAddressOptionsHandler(_repository, AddressTestUser.With());

        var agents = await handler.Handle(new SearchAddressOptions(Role: AddressRole.Agent), default);
        var withInactive = await handler.Handle(new SearchAddressOptions(Role: AddressRole.Agent, IncludeInactive: true), default);
        var limited = await handler.Handle(new SearchAddressOptions(Take: 1), default);

        var agent = agents.Value.Should().ContainSingle().Subject;
        agent.Name.Should().Be("Agent aktiv");
        agent.LegacyId.Should().Be(501);
        agent.Contacts.Should().BeEmpty();
        withInactive.Value.Select(option => option.Name).Should().Equal("Agent aktiv", "Agent inaktiv");
        limited.Value.Should().ContainSingle();
    }

    [Fact]
    public async Task Einzelne_Option_liefert_auch_eine_geloeschte_Adresse_mit_allen_Kontaktpersonen()
    {
        var address = _repository.Seed(1, "Muster", "Anna");
        address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Eins", IsActive = true }, legacyId: 9);
        var removed = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Weg" });
        address.RemoveContact(removed.Id, Now, "anna");
        _repository.Remove(address);
        var handler = new GetAddressOptionHandler(_repository, AddressTestUser.With());

        var result = await handler.Handle(new GetAddressOption(address.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsDeleted.Should().BeTrue();
        result.Value.DisplayName.Should().Be("Muster Anna");
        result.Value.Contacts.Select(contact => (contact.Name, contact.LegacyId, contact.IsDeleted))
            .Should().Equal(("Eins", 9, false), ("Weg", null, true));
    }

    [Fact]
    public async Task Einzelne_Option_ohne_Anmeldung_wird_abgelehnt()
    {
        var address = _repository.Seed(1, "Muster AG");
        var handler = new GetAddressOptionHandler(_repository, AddressTestUser.Anonymous());

        var result = await handler.Handle(new GetAddressOption(address.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Berechtigung_wird_abgelehnt()
    {
        var result = await CreateHandler(AddressTestUser.With(AddressPermissions.View)).Handle(new CreateAddress(Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_vergibt_die_naechste_Nummer_und_legt_Kontaktpersonen_an()
    {
        _repository.Seed(41, "Bestehend");
        var input = Input("Neu AG", new AddressContactInput { Name = "Muster", FirstName = "Anna", IsActive = true, IsMainContact = true });

        var result = await CreateHandler().Handle(new CreateAddress(input), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Single(address => address.Id.Value == result.Value);
        created.Number.Should().Be(42);
        created.Name.Should().Be("Neu AG");
        created.IsActive.Should().BeTrue();
        var contact = created.ActiveContacts.Should().ContainSingle().Subject;
        contact.Number.Should().Be(1);
        contact.DisplayName.Should().Be("Muster Anna");
        contact.IsMainContact.Should().BeTrue();
    }

    [Fact]
    public async Task Create_mit_bestehender_Kontaktperson_wird_abgelehnt()
    {
        var input = Input("Neu AG", new AddressContactInput { Id = Guid.NewGuid(), Name = "Fremd" });

        var result = await CreateHandler().Handle(new CreateAddress(input), default);

        SingleValidationError(result).PropertyName.Should().Be("Data.Contacts");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_mit_unbekannter_Anrede_oder_unbekanntem_Land_wird_abgelehnt()
    {
        var input = Input() with { SalutationId = Guid.NewGuid(), CountryId = Guid.NewGuid() };

        var result = await CreateHandler().Handle(new CreateAddress(input), default);

        result.Errors.Should().AllBeOfType<ValidationError>();
        result.Errors.Cast<ValidationError>().Select(error => error.PropertyName)
            .Should().BeEquivalentTo("Data.SalutationId", "Data.CountryId");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_uebernimmt_bekannte_Verweise_auch_auf_geloeschte_Eintraege()
    {
        var salutation = Salutation.Create(SalutationId.New(), "Herr", "Sehr geehrter Herr", isImpersonal: false);
        await _salutations.AddAsync(salutation);
        _salutations.Remove(salutation);
        var country = _countries.Add(Country.Create(CountryId.New(), "Schweiz", "CH", "CHE"));
        var categories = _filterTerms.Seed(FilterTermGroup.CategoryNumber, "Kategorie");
        var vip = categories.AddTerm(FilterTermId.New(), "VIP");
        var linesOfBusiness = _filterTerms.Seed(FilterTermGroup.LineOfBusinessNumber, "Branche");
        var gallery = linesOfBusiness.AddTerm(FilterTermId.New(), "Galerie");

        var input = Input() with
        {
            SalutationId = salutation.Id.Value,
            CountryId = country.Id.Value,
            CategoryTermIds = [vip.Id.Value],
            LineOfBusinessTermIds = [gallery.Id.Value],
        };

        var result = await CreateHandler().Handle(new CreateAddress(input), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Single();
        created.SalutationId.Should().Be(salutation.Id);
        created.CountryId.Should().Be(country.Id);
        created.CategoryTermIds.Should().Equal(vip.Id.Value);
        created.LineOfBusinessTermIds.Should().Equal(gallery.Id.Value);
    }

    [Fact]
    public async Task Create_mit_Begriff_der_falschen_Gruppe_wird_abgelehnt()
    {
        var linesOfBusiness = _filterTerms.Seed(FilterTermGroup.LineOfBusinessNumber, "Branche");
        var gallery = linesOfBusiness.AddTerm(FilterTermId.New(), "Galerie");
        var input = Input() with { CategoryTermIds = [gallery.Id.Value] };

        var result = await CreateHandler().Handle(new CreateAddress(input), default);

        SingleValidationError(result).PropertyName.Should().Be("Data.CategoryTermIds");
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Adresse_und_Kontaktpersonen_als_Ganzes()
    {
        var address = _repository.Seed(5, "Alt AG");
        var kept = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Bleibt", IsActive = true });
        var dropped = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Geht", IsActive = true });
        var input = Input(
            "Neu AG",
            new AddressContactInput { Id = kept.Id.Value, Name = "Bleibt", Department = "Einkauf", IsActive = true },
            new AddressContactInput { Name = "Neu", IsActive = true });

        var result = await UpdateHandler().Handle(new UpdateAddress(address.Id.Value, address.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        address.Name.Should().Be("Neu AG");
        address.Number.Should().Be(5);
        address.ActiveContacts.Select(contact => (contact.Number, contact.Name, contact.Department))
            .Should().Equal((1, "Bleibt", "Einkauf"), (3, "Neu", string.Empty));
        address.Contacts.Single(contact => contact.Id == dropped.Id).DeletedBy.Should().Be(AddressTestUser.Name);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_einen_Konflikt()
    {
        var address = _repository.Seed(5, "Alt AG");

        var result = await UpdateHandler().Handle(new UpdateAddress(address.Id.Value, address.Version + 1, Input("Neu AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        address.Name.Should().Be("Alt AG");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_einer_unbekannten_Adresse_meldet_nicht_gefunden()
    {
        var result = await UpdateHandler().Handle(new UpdateAddress(Guid.NewGuid(), 0, Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_ohne_Berechtigung_wird_abgelehnt()
    {
        var address = _repository.Seed(5, "Alt AG");

        var result = await UpdateHandler(AddressTestUser.With(AddressPermissions.View, AddressPermissions.Delete))
            .Handle(new UpdateAddress(address.Id.Value, address.Version, Input("Neu AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        address.Name.Should().Be("Alt AG");
    }

    [Fact]
    public async Task Update_mit_fremder_Kontaktperson_verletzt_die_Regel_und_aendert_nichts()
    {
        var address = _repository.Seed(5, "Alt AG");
        var input = Input("Neu AG", new AddressContactInput { Id = Guid.NewGuid(), Name = "Fremd" });

        var result = await UpdateHandler().Handle(new UpdateAddress(address.Id.Value, address.Version, input), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        ((string)error.Metadata[BusinessRuleError.RuleMetadataKey]).Should().Be(AddressEntry.ContactNotFoundRule);
        address.Name.Should().Be("Alt AG");
        _repository.Updates.Should().Be(0);
    }

    // ---- «Aktiv» nur für Administratoren ----------------------------------

    [Fact]
    public async Task Create_ohne_Administrator_gilt_die_Vorgabe_fuer_Aktiv_an_Adresse_und_Kontaktperson()
    {
        var input = Input("Neu AG", new AddressContactInput { Name = "Muster", IsActive = false }) with { IsActive = false };

        var result = await CreateHandler().Handle(new CreateAddress(input), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Single();
        created.IsActive.Should().BeTrue("ohne Administrator gilt die Vorgabe");
        created.ActiveContacts.Should().ContainSingle().Which.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Create_als_Administrator_uebernimmt_Aktiv_aus_der_Eingabe()
    {
        var input = Input("Neu AG", new AddressContactInput { Name = "Muster", IsActive = false }) with { IsActive = false };

        var result = await CreateHandler(AddressTestUser.Administrator()).Handle(new CreateAddress(input), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Single();
        created.IsActive.Should().BeFalse();
        created.ActiveContacts.Should().ContainSingle().Which.IsActive.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_ohne_Administrator_lehnt_eine_Aenderung_von_Aktiv_der_Adresse_ab_und_aendert_nichts(bool wasActive)
    {
        var address = _repository.Seed(5, "Alt AG", configure: data => data.IsActive = wasActive);

        var result = await UpdateHandler().Handle(
            new UpdateAddress(address.Id.Value, address.Version, Input("Neu AG") with { IsActive = !wasActive }), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(AddressRules.ActiveOnlyByAdministratorMessage);
        address.IsActive.Should().Be(wasActive);
        address.Name.Should().Be("Alt AG");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_lehnt_eine_Aenderung_von_Aktiv_einer_Kontaktperson_ab_und_aendert_nichts()
    {
        var address = _repository.Seed(5, "Alt AG");
        var contact = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Bleibt", IsActive = true });
        var input = Input("Neu AG", new AddressContactInput { Id = contact.Id.Value, Name = "Bleibt", IsActive = false });

        var result = await UpdateHandler().Handle(new UpdateAddress(address.Id.Value, address.Version, input), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(AddressRules.ContactActiveOnlyByAdministratorMessage);
        contact.IsActive.Should().BeTrue();
        address.Name.Should().Be("Alt AG");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_aendert_andere_Felder_und_gibt_neuen_Kontaktpersonen_die_Vorgabe()
    {
        var address = _repository.Seed(5, "Alt AG", configure: data => data.IsActive = false);
        var inactive = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Inaktiv", IsActive = false });
        var input = Input(
            "Neu AG",
            new AddressContactInput { Id = inactive.Id.Value, Name = "Inaktiv", Department = "Einkauf", IsActive = false },
            new AddressContactInput { Name = "Neu", IsActive = false }) with { IsActive = false };

        var result = await UpdateHandler().Handle(new UpdateAddress(address.Id.Value, address.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        address.Name.Should().Be("Neu AG");
        address.IsActive.Should().BeFalse();
        address.ActiveContacts.Select(contact => (contact.Name, contact.Department, contact.IsActive))
            .Should().Equal(("Inaktiv", "Einkauf", false), ("Neu", string.Empty, true));
    }

    [Fact]
    public async Task Update_als_Administrator_aendert_Aktiv_an_Adresse_und_Kontaktperson()
    {
        var address = _repository.Seed(5, "Alt AG");
        var contact = address.AddContact(AddressContactId.New(), new AddressContactData { Name = "Bleibt", IsActive = true });
        var input = Input(
            "Alt AG",
            new AddressContactInput { Id = contact.Id.Value, Name = "Bleibt", IsActive = false },
            new AddressContactInput { Name = "Neu", IsActive = false }) with { IsActive = false };

        var result = await UpdateHandler(AddressTestUser.Administrator())
            .Handle(new UpdateAddress(address.Id.Value, address.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        address.IsActive.Should().BeFalse();
        address.ActiveContacts.Select(entry => entry.IsActive).Should().Equal(false, false);
    }

    [Fact]
    public void Das_Kennzeichen_Administrator_traegt_den_Text_der_Systemverwaltung()
    {
        AddressPermissions.Administrator.Should().Be("system.administrator");
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_loescht_logisch()
    {
        var address = _repository.Seed(5, "Alt AG");
        var handler = new DeleteAddressHandler(_repository, AddressTestUser.Editor());

        var result = await handler.Handle(new DeleteAddress(address.Id.Value, address.Version), default);

        result.IsSuccess.Should().BeTrue();
        address.IsDeleted.Should().BeTrue();
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var address = _repository.Seed(5, "Alt AG");
        var handler = new DeleteAddressHandler(_repository, AddressTestUser.With(AddressPermissions.View, AddressPermissions.Edit));

        var result = await handler.Handle(new DeleteAddress(address.Id.Value, address.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        address.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_meldet_einen_Konflikt()
    {
        var address = _repository.Seed(5, "Alt AG");
        var handler = new DeleteAddressHandler(_repository, AddressTestUser.Editor());

        var result = await handler.Handle(new DeleteAddress(address.Id.Value, address.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        address.IsDeleted.Should().BeFalse();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validierung_verlangt_den_Namen_der_Adresse_und_der_Kontaktperson()
    {
        var validator = new CreateAddressValidator();
        var input = new AddressInput { Name = " ", Contacts = [new AddressContactInput { Name = string.Empty }] };

        var result = validator.Validate(new CreateAddress(input));

        result.Errors.Select(error => error.ErrorMessage)
            .Should().BeEquivalentTo(AddressRules.NameRequiredMessage, AddressRules.ContactNameRequiredMessage);
    }

    [Fact]
    public void Validierung_lehnt_unbekannte_Sprache_und_zwei_Hauptpersonen_ab()
    {
        var validator = new UpdateAddressValidator();
        var input = new AddressInput
        {
            Name = "Muster AG",
            Language = "es",
            Contacts =
            [
                new AddressContactInput { Name = "Eins", IsMainContact = true },
                new AddressContactInput { Name = "Zwei", IsMainContact = true },
            ],
        };

        var result = validator.Validate(new UpdateAddress(Guid.NewGuid(), 1, input));

        result.Errors.Select(error => error.ErrorMessage)
            .Should().BeEquivalentTo(AddressRules.LanguageMessage, AddressRules.MainContactMessage);
    }

    [Fact]
    public void Validierung_laesst_eine_vollstaendige_Adresse_zu()
    {
        var validator = new CreateAddressValidator();

        validator.Validate(new CreateAddress(Input("Muster AG", new AddressContactInput { Name = "Eins" }))).IsValid.Should().BeTrue();
    }
}
