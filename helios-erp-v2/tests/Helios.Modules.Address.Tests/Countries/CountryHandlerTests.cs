using FluentAssertions;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Tests.Countries;

public sealed class CountryHandlerTests
{
    private readonly InMemoryCountryRepository _repository = new();

    private Country Seed(string name, string isoAlpha2, string isoAlpha3, int? legacyId = null, string? french = null) =>
        _repository.Add(Country.Create(
            CountryId.New(),
            name,
            isoAlpha2,
            isoAlpha3,
            addressCode: isoAlpha2,
            isoNumeric: legacyId,
            phonePrefix: null,
            translations: french is null ? null : [new CountryName(LanguageCode.Fr, french)],
            legacyId: legacyId));

    private ListCountryOptionsHandler ListHandler(bool signedIn = true) =>
        new(_repository, signedIn ? CountryTestUser.SignedIn() : CountryTestUser.Anonymous());

    private GetCountryOptionHandler GetHandler(bool signedIn = true) =>
        new(_repository, signedIn ? CountryTestUser.SignedIn() : CountryTestUser.Anonymous());

    // ---- Liste -----------------------------------------------------------

    [Fact]
    public async Task List_verlangt_nur_eine_Anmeldung_und_liefert_alle_Angaben()
    {
        Seed("Schweiz", "CH", "CHE", legacyId: 756, french: "Suisse");

        var result = await ListHandler().Handle(new ListCountryOptions(), default);

        result.IsSuccess.Should().BeTrue();
        var option = result.Value.Should().ContainSingle().Subject;
        option.LegacyId.Should().Be(756);
        option.IsoAlpha2.Should().Be("CH");
        option.IsoAlpha3.Should().Be("CHE");
        option.AddressCode.Should().Be("CH");
        option.IsoNumeric.Should().Be(756);
        option.PhonePrefix.Should().BeEmpty();
        option.Name.Should().Be("Schweiz");
        option.IsDeleted.Should().BeFalse();
        option.Names.Should().Equal(new CountryNameDto("de", "Schweiz"), new CountryNameDto("fr", "Suisse"));
    }

    [Fact]
    public async Task List_ohne_Anmeldung_wird_abgelehnt()
    {
        Seed("Schweiz", "CH", "CHE");

        var result = await ListHandler(signedIn: false).Handle(new ListCountryOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task List_sortiert_nach_dem_deutschen_Namen_ohne_Ruecksicht_auf_Gross_und_Kleinschreibung()
    {
        Seed("Schweiz", "CH", "CHE");
        Seed("deutschland", "DE", "DEU");
        Seed("Österreich", "AT", "AUT");
        Seed("Portugal", "PT", "PRT");
        Seed("Italien", "IT", "ITA");

        var result = await ListHandler().Handle(new ListCountryOptions(), default);

        result.Value.Select(option => option.Name)
            .Should().Equal("deutschland", "Italien", "Österreich", "Portugal", "Schweiz");
    }

    [Fact]
    public async Task List_in_einer_Sprache_liefert_und_sortiert_nach_dem_Namen_dieser_Sprache()
    {
        Seed("Schweiz", "CH", "CHE", french: "Suisse");
        Seed("Deutschland", "DE", "DEU", french: "Allemagne");
        Seed("Togo", "TG", "TGO");

        var result = await ListHandler().Handle(new ListCountryOptions("FR"), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(option => option.Name)
            .Should().Equal("Allemagne", "Suisse", "Togo");
        result.Value[2].NameIn(LanguageCode.Fr).Should().Be("Togo", "ohne französischen Namen gilt der deutsche");
        result.Value[0].NameIn(LanguageCode.De).Should().Be("Deutschland");
    }

    [Fact]
    public async Task List_mit_unbekannter_Sprache_wird_abgelehnt()
    {
        Seed("Schweiz", "CH", "CHE");

        var result = await ListHandler().Handle(new ListCountryOptions("es"), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Subject;
        error.PropertyName.Should().Be("language");
    }

    [Fact]
    public async Task List_liefert_Geloeschte_nur_auf_Wunsch()
    {
        Seed("Schweiz", "CH", "CHE");
        InMemoryCountryRepository.Delete(Seed("Jugoslawien", "YU", "YUG"));

        var active = await ListHandler().Handle(new ListCountryOptions(), default);
        var all = await ListHandler().Handle(new ListCountryOptions(IncludeDeleted: true), default);

        active.Value.Select(option => option.Name).Should().Equal("Schweiz");
        all.Value.Select(option => (option.Name, option.IsDeleted))
            .Should().Equal(("Jugoslawien", true), ("Schweiz", false));
    }

    [Fact]
    public async Task List_laesst_Laender_mit_fehlendem_oder_doppeltem_Code_stehen()
    {
        Seed("Kosovo", string.Empty, string.Empty, legacyId: 900);
        Seed("Serbien", "RS", "SRB", legacyId: 688);
        Seed("Serbien und Montenegro", "RS", "SCG", legacyId: 891);

        var result = await ListHandler().Handle(new ListCountryOptions(), default);

        result.Value.Select(option => (option.LegacyId, option.IsoAlpha2))
            .Should().Equal((900, string.Empty), (688, "RS"), (891, "RS"));
    }

    [Fact]
    public async Task List_ohne_Laender_ist_leer()
    {
        var result = await ListHandler().Handle(new ListCountryOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    // ---- Einzelabruf -----------------------------------------------------

    [Fact]
    public async Task Get_liefert_das_Land_in_der_verlangten_Sprache()
    {
        var country = Seed("Schweiz", "CH", "CHE", legacyId: 756, french: "Suisse");

        var german = await GetHandler().Handle(new GetCountryOption(country.Id.Value), default);
        var french = await GetHandler().Handle(new GetCountryOption(country.Id.Value, "fr"), default);
        var italian = await GetHandler().Handle(new GetCountryOption(country.Id.Value, "it"), default);

        german.Value.Id.Should().Be(country.Id.Value);
        german.Value.Name.Should().Be("Schweiz");
        french.Value.Name.Should().Be("Suisse");
        italian.Value.Name.Should().Be("Schweiz", "auf Italienisch ist nichts erfasst");
    }

    [Fact]
    public async Task Get_findet_auch_ein_geloeschtes_Land()
    {
        var deleted = Seed("Jugoslawien", "YU", "YUG", legacyId: 890);
        InMemoryCountryRepository.Delete(deleted);

        var result = await GetHandler().Handle(new GetCountryOption(deleted.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsDeleted.Should().BeTrue();
        result.Value.Name.Should().Be("Jugoslawien");
        result.Value.LegacyId.Should().Be(890);
    }

    [Fact]
    public async Task Get_unbekanntes_Land_meldet_nicht_gefunden()
    {
        Seed("Schweiz", "CH", "CHE");

        var result = await GetHandler().Handle(new GetCountryOption(Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Get_ohne_Anmeldung_wird_abgelehnt()
    {
        var country = Seed("Schweiz", "CH", "CHE");

        var result = await GetHandler(signedIn: false).Handle(new GetCountryOption(country.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Get_mit_unbekannter_Sprache_wird_abgelehnt()
    {
        var country = Seed("Schweiz", "CH", "CHE");

        var result = await GetHandler().Handle(new GetCountryOption(country.Id.Value, "xx"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
    }
}
