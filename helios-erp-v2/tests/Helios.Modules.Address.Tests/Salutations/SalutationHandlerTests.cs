using FluentAssertions;
using Helios.Modules.Address.Application.Salutations;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Tests.Salutations;

public sealed class SalutationHandlerTests
{
    private static readonly IReadOnlyList<SalutationTranslationInput> NoTranslations = [];

    private readonly InMemorySalutationRepository _repository = new();

    private async Task<Salutation> SeedAsync(string name, string letterForm = "", bool isImpersonal = false, int? legacyId = null)
    {
        var salutation = Salutation.Create(
            SalutationId.New(),
            name,
            letterForm,
            isImpersonal,
            [new SalutationText(LanguageCode.Fr, name + " (fr)", string.Empty)],
            legacyId);
        await _repository.AddAsync(salutation);
        return salutation;
    }

    // ---- Liste und Einzelabruf der Maske ---------------------------------

    [Fact]
    public async Task List_ohne_Berechtigung_wird_abgelehnt()
    {
        await SeedAsync("Herr");
        var handler = new ListSalutationsHandler(_repository, TestUser.With(SalutationPermissions.Edit));

        var result = await handler.Handle(new ListSalutations(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sortiert_nach_Anrede_und_laesst_Geloeschte_weg()
    {
        await SeedAsync("Herr", "Sehr geehrter Herr");
        await SeedAsync("Firma", "Sehr geehrte Damen und Herren", isImpersonal: true);
        var deleted = await SeedAsync("Alt");
        _repository.Remove(deleted);
        var handler = new ListSalutationsHandler(_repository, TestUser.With(SalutationPermissions.View));

        var result = await handler.Handle(new ListSalutations(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(dto => dto.Name).Should().Equal("Firma", "Herr");
        var firma = result.Value[0];
        firma.LetterForm.Should().Be("Sehr geehrte Damen und Herren");
        firma.IsImpersonal.Should().BeTrue();
        firma.Translations.Should().ContainSingle().Which.Should().Be(new SalutationTextDto("fr", "Firma (fr)", string.Empty));
    }

    [Fact]
    public async Task Get_liefert_die_Anrede()
    {
        var salutation = await SeedAsync("Herr", "Sehr geehrter Herr");
        var handler = new GetSalutationHandler(_repository, TestUser.With(SalutationPermissions.View));

        var result = await handler.Handle(new GetSalutation(salutation.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(salutation.Id.Value);
        result.Value.Name.Should().Be("Herr");
        result.Value.Version.Should().Be(salutation.Version);
    }

    [Fact]
    public async Task Get_ohne_Berechtigung_wird_abgelehnt()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new GetSalutationHandler(_repository, TestUser.With());

        var result = await handler.Handle(new GetSalutation(salutation.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_unbekannter_oder_geloeschter_Anrede_meldet_nicht_gefunden()
    {
        var deleted = await SeedAsync("Alt");
        _repository.Remove(deleted);
        var handler = new GetSalutationHandler(_repository, TestUser.Editor());

        var unknown = await handler.Handle(new GetSalutation(Guid.NewGuid()), default);
        var gone = await handler.Handle(new GetSalutation(deleted.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesezugriff für andere Module -----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync("Herr", "Sehr geehrter Herr", legacyId: 1);
        var handler = new ListSalutationOptionsHandler(_repository, TestUser.With());

        var result = await handler.Handle(new ListSalutationOptions(), default);

        result.IsSuccess.Should().BeTrue();
        var option = result.Value.Should().ContainSingle().Subject;
        option.LegacyId.Should().Be(1);
        option.IsDeleted.Should().BeFalse();
        option.Texts.Select(text => text.Language).Should().Equal("de", "fr");
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_werden_abgelehnt()
    {
        await SeedAsync("Herr");

        var list = await new ListSalutationOptionsHandler(_repository, TestUser.Anonymous())
            .Handle(new ListSalutationOptions(), default);
        var single = await new GetSalutationOptionHandler(_repository, TestUser.Anonymous())
            .Handle(new GetSalutationOption(Guid.NewGuid()), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_liefern_Geloeschte_nur_auf_Wunsch()
    {
        await SeedAsync("Herr");
        var deleted = await SeedAsync("Alt");
        _repository.Remove(deleted);
        var handler = new ListSalutationOptionsHandler(_repository, TestUser.With());

        var active = await handler.Handle(new ListSalutationOptions(), default);
        var all = await handler.Handle(new ListSalutationOptions(IncludeDeleted: true), default);

        active.Value.Should().ContainSingle();
        all.Value.Select(option => (option.NameIn(LanguageCode.De), option.IsDeleted))
            .Should().Equal(("Alt", true), ("Herr", false));
    }

    [Fact]
    public async Task Option_einer_geloeschten_Anrede_bleibt_lesbar()
    {
        var deleted = await SeedAsync("Alt", "Guten Tag");
        _repository.Remove(deleted);
        var handler = new GetSalutationOptionHandler(_repository, TestUser.With());

        var result = await handler.Handle(new GetSalutationOption(deleted.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsDeleted.Should().BeTrue();
        result.Value.LetterFormIn(LanguageCode.De).Should().Be("Guten Tag");
    }

    [Fact]
    public async Task Option_unbekannter_Anrede_meldet_nicht_gefunden()
    {
        var handler = new GetSalutationOptionHandler(_repository, TestUser.With());

        var result = await handler.Handle(new GetSalutationOption(Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Option_liefert_Text_in_der_Sprache_sonst_auf_Deutsch()
    {
        var salutation = await SeedAsync("Herr", "Sehr geehrter Herr");
        var handler = new GetSalutationOptionHandler(_repository, TestUser.With());

        var option = (await handler.Handle(new GetSalutationOption(salutation.Id.Value), default)).Value;

        option.NameIn(LanguageCode.Fr).Should().Be("Herr (fr)");
        option.LetterFormIn(LanguageCode.Fr).Should().Be("Sehr geehrter Herr", "die französische Briefanrede ist leer");
        option.NameIn(LanguageCode.It).Should().Be("Herr", "auf Italienisch ist nichts erfasst");
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Berechtigung_wird_abgelehnt()
    {
        var handler = new CreateSalutationHandler(_repository, TestUser.With(SalutationPermissions.View));

        var result = await handler.Handle(new CreateSalutation("Herr", null, false, NoTranslations), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Anrede_mit_Uebersetzungen_an()
    {
        var handler = new CreateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new CreateSalutation(
                " Frau ",
                "Sehr geehrte Frau",
                false,
                [new SalutationTranslationInput("FR", "Madame", null), new SalutationTranslationInput("it", " ", null)]),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Frau");
        created.NameFr.Should().Be("Madame");
        created.GetTranslations().Should().ContainSingle("die leere italienische Zeile entfällt");
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new CreateSalutation("Herr", null, false, [new SalutationTranslationInput("de", "Herr", null)]), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("address.salutation.translation_in_default_language");
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Sprache_ab()
    {
        var handler = new CreateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new CreateSalutation("Herr", null, false, [new SalutationTranslationInput("es", "Señor", null)]), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("address.salutation.translation_language_unknown");
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Anrede()
    {
        var salutation = await SeedAsync("Herr", "Sehr geehrter Herr");
        var handler = new UpdateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new UpdateSalutation(
                salutation.Id.Value,
                salutation.Version,
                "Herrn",
                "Guten Tag Herr",
                true,
                [new SalutationTranslationInput("en", "Mr", "Dear Mr")]),
            default);

        result.IsSuccess.Should().BeTrue();
        salutation.Name.Should().Be("Herrn");
        salutation.LetterForm.Should().Be("Guten Tag Herr");
        salutation.IsImpersonal.Should().BeTrue();
        salutation.NameFr.Should().BeEmpty("Französisch wurde nicht mehr mitgegeben");
        salutation.LetterFormEn.Should().Be("Dear Mr");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Berechtigung_wird_abgelehnt()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new UpdateSalutationHandler(_repository, TestUser.With(SalutationPermissions.View, SalutationPermissions.Delete));

        var result = await handler.Handle(
            new UpdateSalutation(salutation.Id.Value, salutation.Version, "Herrn", null, false, NoTranslations), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        salutation.Name.Should().Be("Herr");
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new UpdateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new UpdateSalutation(salutation.Id.Value, salutation.Version + 5, "Herrn", null, false, NoTranslations), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        salutation.Name.Should().Be("Herr", "die Anrede bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannter_Anrede_meldet_nicht_gefunden()
    {
        var handler = new UpdateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new UpdateSalutation(Guid.NewGuid(), 0, "Herr", null, false, NoTranslations), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_als_Fehler_zurueck_und_aendert_nichts()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new UpdateSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(
            new UpdateSalutation(
                salutation.Id.Value,
                salutation.Version,
                "Herrn",
                null,
                false,
                [new SalutationTranslationInput("fr", "M.", null), new SalutationTranslationInput("fr", "Monsieur", null)]),
            default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("address.salutation.translation_duplicate");
        salutation.Name.Should().Be("Herr");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_loescht_logisch()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new DeleteSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(new DeleteSalutation(salutation.Id.Value, salutation.Version), default);

        result.IsSuccess.Should().BeTrue();
        salutation.IsDeleted.Should().BeTrue();
        _repository.All.Should().ContainSingle("die Zeile bleibt als Historie erhalten");
    }

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new DeleteSalutationHandler(_repository, TestUser.With(SalutationPermissions.View, SalutationPermissions.Edit));

        var result = await handler.Handle(new DeleteSalutation(salutation.Id.Value, salutation.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        salutation.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_meldet_Konflikt()
    {
        var salutation = await SeedAsync("Herr");
        var handler = new DeleteSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(new DeleteSalutation(salutation.Id.Value, salutation.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        salutation.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_unbekannter_Anrede_meldet_nicht_gefunden()
    {
        var handler = new DeleteSalutationHandler(_repository, TestUser.Editor());

        var result = await handler.Handle(new DeleteSalutation(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_die_Anrede_und_begrenzt_die_Laengen()
    {
        var validator = new CreateSalutationValidator();

        validator.Validate(new CreateSalutation("Herr", null, false, NoTranslations)).IsValid.Should().BeTrue();
        validator.Validate(new CreateSalutation(" ", null, false, NoTranslations))
            .Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateSalutation.Name))
            .Which.ErrorMessage.Should().Be("Die Anrede ist erforderlich.");
        validator.Validate(new CreateSalutation(new string('x', Salutation.NameMaxLength + 1), null, false, NoTranslations))
            .Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateSalutation.Name));
        validator.Validate(new CreateSalutation("Herr", new string('x', Salutation.LetterFormMaxLength + 1), false, NoTranslations))
            .Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateSalutation.LetterForm));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("")]
    public void Validator_lehnt_unzulaessige_Sprache_einer_Uebersetzung_ab(string language)
    {
        var validator = new CreateSalutationValidator();

        var result = validator.Validate(
            new CreateSalutation("Herr", null, false, [new SalutationTranslationInput(language, "x", null)]));

        result.Errors.Should().ContainSingle(error => error.PropertyName == nameof(CreateSalutation.Translations))
            .Which.ErrorMessage.Should().Be(SalutationRules.TranslationLanguageMessage);
    }

    [Fact]
    public void Validator_prueft_Uebersetzungen()
    {
        var validator = new UpdateSalutationValidator();
        var id = Guid.NewGuid();

        validator.Validate(new UpdateSalutation(
                id, 1, "Herr", null, false, [new SalutationTranslationInput("fr", "Monsieur", "Monsieur"), new SalutationTranslationInput("en", "Mr", null)]))
            .IsValid.Should().BeTrue();
        validator.Validate(new UpdateSalutation(
                id, 1, "Herr", null, false, [new SalutationTranslationInput("fr", "M.", null), new SalutationTranslationInput("FR", "Monsieur", null)]))
            .IsValid.Should().BeFalse("eine Sprache darf nur einmal vorkommen");
        validator.Validate(new UpdateSalutation(
                id, 1, "Herr", null, false, [new SalutationTranslationInput("fr", new string('x', Salutation.NameMaxLength + 1), null)]))
            .IsValid.Should().BeFalse();
        validator.Validate(new UpdateSalutation(Guid.Empty, 1, "Herr", null, false, NoTranslations))
            .Errors.Should().ContainSingle(error => error.PropertyName == nameof(UpdateSalutation.Id));
    }

    [Fact]
    public void Validator_fuer_Loeschen_verlangt_eine_Id()
    {
        var validator = new DeleteSalutationValidator();

        validator.Validate(new DeleteSalutation(Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        validator.Validate(new DeleteSalutation(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }
}
