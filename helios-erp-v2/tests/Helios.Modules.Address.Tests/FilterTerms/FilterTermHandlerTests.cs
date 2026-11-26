using FluentAssertions;
using Helios.Modules.Address.Application.FilterTerms;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Address.Tests.FilterTerms;

public sealed class FilterTermHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryFilterTermGroupRepository _repository = new();
    private readonly FilterTermClock _clock = new(Now);

    /// <summary>«Kategorie» (1) mit «VIP»; «Branche» (2) mit «Galerie», «architekt» und dem gelöschten «Alt».</summary>
    private (FilterTermGroup Category, FilterTermGroup LineOfBusiness, FilterTerm Gallery, FilterTerm Architect, FilterTerm Old) Seed()
    {
        var lineOfBusiness = _repository.Seed(FilterTermGroup.LineOfBusinessNumber, "Branche", legacyId: 2);
        var gallery = lineOfBusiness.AddTerm(FilterTermId.New(), "Galerie", legacyId: 11);
        var architect = lineOfBusiness.AddTerm(FilterTermId.New(), "architekt", legacyId: 12);
        var old = lineOfBusiness.AddTerm(FilterTermId.New(), "Alt", legacyId: 13);
        lineOfBusiness.RemoveTerm(old.Id, Now, "test");

        var category = _repository.Seed(FilterTermGroup.CategoryNumber, "Kategorie", legacyId: 1);
        category.AddTerm(FilterTermId.New(), "VIP");

        return (category, lineOfBusiness, gallery, architect, old);
    }

    private static string RuleOf(FluentResults.ResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Liste und Einzelabruf der Maske ---------------------------------

    [Fact]
    public async Task List_ohne_Berechtigung_wird_abgelehnt()
    {
        Seed();
        var handler = new ListFilterTermGroupsHandler(_repository, FilterTermUser.With(FilterTermPermissions.Edit));

        var result = await handler.Handle(new ListFilterTermGroups(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sortiert_Gruppen_nach_Nummer_und_Begriffe_nach_Text_und_laesst_Geloeschtes_weg()
    {
        var (_, lineOfBusiness, _, _, _) = Seed();
        _repository.Remove(_repository.Seed(7, "Gelöschte Gruppe"));
        var handler = new ListFilterTermGroupsHandler(_repository, FilterTermUser.With(FilterTermPermissions.View));

        var result = await handler.Handle(new ListFilterTermGroups(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => (group.Number, group.Name)).Should().Equal((1, "Kategorie"), (2, "Branche"));
        var listed = result.Value[1];
        listed.Id.Should().Be(lineOfBusiness.Id.Value);
        listed.Version.Should().Be(lineOfBusiness.Version);
        // Die Sortierung achtet nicht auf Gross- und Kleinschreibung; «Alt» ist gelöscht.
        listed.Terms.Select(term => term.Name).Should().Equal("architekt", "Galerie");
    }

    [Fact]
    public async Task Get_liefert_die_Gruppe_mit_ihren_Begriffen()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new GetFilterTermGroupHandler(_repository, FilterTermUser.With(FilterTermPermissions.View));

        var result = await handler.Handle(new GetFilterTermGroup(lineOfBusiness.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be(2);
        result.Value.Terms.Should().HaveCount(2);
        result.Value.Terms.Should().Contain(new FilterTermDto(gallery.Id.Value, "Galerie", gallery.Version));
    }

    [Fact]
    public async Task Get_ohne_Berechtigung_wird_abgelehnt()
    {
        var (category, _, _, _, _) = Seed();
        var handler = new GetFilterTermGroupHandler(_repository, FilterTermUser.With());

        var result = await handler.Handle(new GetFilterTermGroup(category.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_unbekannter_oder_geloeschter_Gruppe_meldet_nicht_gefunden()
    {
        var deleted = _repository.Seed(7, "Gelöschte Gruppe");
        _repository.Remove(deleted);
        var handler = new GetFilterTermGroupHandler(_repository, FilterTermUser.Editor());

        var unknown = await handler.Handle(new GetFilterTermGroup(Guid.NewGuid()), default);
        var gone = await handler.Handle(new GetFilterTermGroup(deleted.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesezugriff für andere Masken -----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        var (_, _, gallery, _, _) = Seed();
        var handler = new ListFilterTermOptionsHandler(_repository, FilterTermUser.With());

        var result = await handler.Handle(new ListFilterTermOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Number).Should().Equal(1, 2);
        var lineOfBusiness = result.Value[1];
        lineOfBusiness.IsDeleted.Should().BeFalse();
        lineOfBusiness.Terms.Select(term => term.Name).Should().Equal("architekt", "Galerie");
        lineOfBusiness.Terms[1].Should().Be(new FilterTermOptionDto(gallery.Id.Value, 11, "Galerie", false));
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_werden_abgelehnt()
    {
        Seed();
        var handler = new ListFilterTermOptionsHandler(_repository, FilterTermUser.Anonymous());

        var result = await handler.Handle(new ListFilterTermOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_liefern_Geloeschtes_nur_auf_Wunsch()
    {
        var (_, _, _, _, old) = Seed();
        var deletedGroup = _repository.Seed(7, "Gelöschte Gruppe");
        deletedGroup.AddTerm(FilterTermId.New(), "Verwaist");
        _repository.Remove(deletedGroup);
        var handler = new ListFilterTermOptionsHandler(_repository, FilterTermUser.With());

        var active = await handler.Handle(new ListFilterTermOptions(), default);
        var all = await handler.Handle(new ListFilterTermOptions(IncludeDeleted: true), default);

        active.Value.Select(group => group.Number).Should().Equal(1, 2);
        active.Value[1].Terms.Should().NotContain(term => term.Id == old.Id.Value);

        all.Value.Select(group => (group.Number, group.IsDeleted)).Should().Equal((1, false), (2, false), (7, true));
        all.Value[1].Terms.Select(term => (term.Name, term.IsDeleted))
            .Should().Equal(("Alt", true), ("architekt", false), ("Galerie", false));
        all.Value[2].Terms.Should().ContainSingle()
            .Which.IsDeleted.Should().BeTrue("in einer gelöschten Gruppe steht kein Begriff mehr zur Auswahl");
    }

    // ---- Gruppen der Maske «Adresse» anlegen ------------------------------

    [Fact]
    public async Task Standardgruppen_ohne_Berechtigung_werden_abgelehnt()
    {
        var handler = new CreateStandardFilterTermGroupsHandler(_repository, FilterTermUser.With(FilterTermPermissions.View));

        var result = await handler.Handle(new CreateStandardFilterTermGroups(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Standardgruppen_werden_angelegt_wenn_sie_fehlen()
    {
        var handler = new CreateStandardFilterTermGroupsHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new CreateStandardFilterTermGroups(), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Select(group => (group.Number, group.Name)).Should().Equal((1, "Kategorie"), (2, "Branche"));
        _repository.All.Should().OnlyContain(group => group.LegacyId == null && group.Terms.Count == 0);
    }

    [Fact]
    public async Task Standardgruppen_lassen_vorhandene_Gruppen_unberuehrt_und_sind_wiederholbar()
    {
        var existing = _repository.Seed(FilterTermGroup.CategoryNumber, "Kundenkategorie");
        var handler = new CreateStandardFilterTermGroupsHandler(_repository, FilterTermUser.Editor());

        var first = await handler.Handle(new CreateStandardFilterTermGroups(), default);
        var second = await handler.Handle(new CreateStandardFilterTermGroups(), default);

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(2);
        existing.Name.Should().Be("Kundenkategorie");
        _repository.All.Should().ContainSingle(group => group.Number == FilterTermGroup.LineOfBusinessNumber);
    }

    [Fact]
    public async Task Standardgruppen_legen_eine_geloeschte_Gruppe_nicht_neu_an()
    {
        _repository.Remove(_repository.Seed(FilterTermGroup.CategoryNumber, "Kategorie"));
        var handler = new CreateStandardFilterTermGroupsHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new CreateStandardFilterTermGroups(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.All.Should().ContainSingle("die Nummer einer gelöschten Gruppe bleibt belegt");
    }

    // ---- Gruppe ändern ----------------------------------------------------

    [Fact]
    public async Task UpdateGroup_aendert_den_Namen_und_laesst_die_Nummer_stehen()
    {
        var (category, _, _, _, _) = Seed();
        var handler = new UpdateFilterTermGroupHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new UpdateFilterTermGroup(category.Id.Value, category.Version, " Kundenkategorie "), default);

        result.IsSuccess.Should().BeTrue();
        category.Name.Should().Be("Kundenkategorie");
        category.Number.Should().Be(1);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateGroup_ohne_Berechtigung_wird_abgelehnt()
    {
        var (category, _, _, _, _) = Seed();
        var handler = new UpdateFilterTermGroupHandler(
            _repository, FilterTermUser.With(FilterTermPermissions.View, FilterTermPermissions.Delete));

        var result = await handler.Handle(new UpdateFilterTermGroup(category.Id.Value, category.Version, "Neu"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        category.Name.Should().Be("Kategorie");
    }

    [Fact]
    public async Task UpdateGroup_mit_veralteter_Version_meldet_Konflikt()
    {
        var (category, _, _, _, _) = Seed();
        var handler = new UpdateFilterTermGroupHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new UpdateFilterTermGroup(category.Id.Value, category.Version + 5, "Neu"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        category.Name.Should().Be("Kategorie");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task UpdateGroup_unbekannter_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new UpdateFilterTermGroupHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new UpdateFilterTermGroup(Guid.NewGuid(), 0, "Neu"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task UpdateGroup_gibt_Regelverletzung_als_Fehler_zurueck()
    {
        var (category, _, _, _, _) = Seed();
        var handler = new UpdateFilterTermGroupHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new UpdateFilterTermGroup(category.Id.Value, category.Version, "  "), default);

        RuleOf(result).Should().Be(FilterTermGroup.GroupNameInvalidRule);
        category.Name.Should().Be("Kategorie");
        _repository.Updates.Should().Be(0);
    }

    // ---- Begriff hinzufügen -----------------------------------------------

    [Fact]
    public async Task AddTerm_fuegt_den_Begriff_hinzu_und_gibt_seine_Id_zurueck()
    {
        var (_, lineOfBusiness, _, _, _) = Seed();
        var handler = new AddFilterTermHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new AddFilterTerm(lineOfBusiness.Id.Value, " Museum "), default);

        result.IsSuccess.Should().BeTrue();
        var added = lineOfBusiness.ActiveTerms.Should().ContainSingle(term => term.Id.Value == result.Value).Subject;
        added.Name.Should().Be("Museum");
        added.LegacyId.Should().BeNull();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task AddTerm_ohne_Berechtigung_wird_abgelehnt()
    {
        var (_, lineOfBusiness, _, _, _) = Seed();
        var handler = new AddFilterTermHandler(_repository, FilterTermUser.With(FilterTermPermissions.View));

        var result = await handler.Handle(new AddFilterTerm(lineOfBusiness.Id.Value, "Museum"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        lineOfBusiness.Terms.Should().HaveCount(3);
    }

    [Fact]
    public async Task AddTerm_in_unbekannter_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new AddFilterTermHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new AddFilterTerm(Guid.NewGuid(), "Museum"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task AddTerm_lehnt_einen_vorhandenen_Text_ab()
    {
        var (_, lineOfBusiness, _, _, _) = Seed();
        var handler = new AddFilterTermHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(new AddFilterTerm(lineOfBusiness.Id.Value, "GALERIE"), default);

        RuleOf(result).Should().Be(FilterTermRules.TermNameTaken);
        lineOfBusiness.Terms.Should().HaveCount(3);
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task AddTerm_erlaubt_denselben_Text_in_einer_anderen_Gruppe_und_den_eines_geloeschten_Begriffs()
    {
        var (category, lineOfBusiness, _, _, _) = Seed();
        var handler = new AddFilterTermHandler(_repository, FilterTermUser.Editor());

        var otherGroup = await handler.Handle(new AddFilterTerm(category.Id.Value, "Galerie"), default);
        var deletedText = await handler.Handle(new AddFilterTerm(lineOfBusiness.Id.Value, "Alt"), default);

        otherGroup.IsSuccess.Should().BeTrue();
        deletedText.IsSuccess.Should().BeTrue();
    }

    // ---- Begriff ändern ---------------------------------------------------

    [Fact]
    public async Task UpdateTerm_aendert_den_Text()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new UpdateFilterTermHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(
            new UpdateFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version, "Kunstgalerie"), default);

        result.IsSuccess.Should().BeTrue();
        gallery.Name.Should().Be("Kunstgalerie");
        gallery.LegacyId.Should().Be(11);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateTerm_ohne_Berechtigung_wird_abgelehnt()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new UpdateFilterTermHandler(
            _repository, FilterTermUser.With(FilterTermPermissions.View, FilterTermPermissions.Delete));

        var result = await handler.Handle(
            new UpdateFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version, "Kunstgalerie"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        gallery.Name.Should().Be("Galerie");
    }

    [Fact]
    public async Task UpdateTerm_mit_veralteter_Version_meldet_Konflikt()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new UpdateFilterTermHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(
            new UpdateFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version + 1, "Kunstgalerie"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        gallery.Name.Should().Be("Galerie");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task UpdateTerm_meldet_nicht_gefunden_fuer_unbekannte_Gruppe_unbekannten_geloeschten_oder_fremden_Begriff()
    {
        var (category, lineOfBusiness, gallery, _, old) = Seed();
        var handler = new UpdateFilterTermHandler(_repository, FilterTermUser.Editor());

        var unknownGroup = await handler.Handle(new UpdateFilterTerm(Guid.NewGuid(), gallery.Id.Value, 0, "X"), default);
        var unknownTerm = await handler.Handle(new UpdateFilterTerm(lineOfBusiness.Id.Value, Guid.NewGuid(), 0, "X"), default);
        var deletedTerm = await handler.Handle(new UpdateFilterTerm(lineOfBusiness.Id.Value, old.Id.Value, old.Version, "X"), default);
        var termOfOtherGroup = await handler.Handle(new UpdateFilterTerm(category.Id.Value, gallery.Id.Value, gallery.Version, "X"), default);

        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownTerm.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deletedTerm.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        termOfOtherGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gallery.Name.Should().Be("Galerie");
        old.Name.Should().Be("Alt");
    }

    [Fact]
    public async Task UpdateTerm_lehnt_den_Text_eines_anderen_Begriffs_ab()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new UpdateFilterTermHandler(_repository, FilterTermUser.Editor());

        var result = await handler.Handle(
            new UpdateFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version, "Architekt"), default);

        RuleOf(result).Should().Be(FilterTermRules.TermNameTaken);
        gallery.Name.Should().Be("Galerie");
        _repository.Updates.Should().Be(0);
    }

    // ---- Begriff löschen --------------------------------------------------

    [Fact]
    public async Task DeleteTerm_markiert_den_Begriff_und_behaelt_ihn_fuer_bestehende_Verweise()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new DeleteFilterTermHandler(_repository, FilterTermUser.Editor(), _clock);

        var result = await handler.Handle(
            new DeleteFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version), default);

        result.IsSuccess.Should().BeTrue();
        gallery.IsDeleted.Should().BeTrue();
        gallery.DeletedAt.Should().Be(Now);
        gallery.DeletedBy.Should().Be(FilterTermUser.Name);
        lineOfBusiness.Terms.Should().Contain(gallery);
        lineOfBusiness.ActiveTerms.Should().NotContain(gallery);
        _repository.Updates.Should().Be(1);

        // Andere Masken können den gelöschten Begriff weiterhin beschriften.
        var options = await new ListFilterTermOptionsHandler(_repository, FilterTermUser.With())
            .Handle(new ListFilterTermOptions(IncludeDeleted: true), default);
        options.Value.SelectMany(group => group.Terms)
            .Should().Contain(new FilterTermOptionDto(gallery.Id.Value, 11, "Galerie", true));
    }

    [Fact]
    public async Task DeleteTerm_verlangt_das_Loeschrecht()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new DeleteFilterTermHandler(
            _repository, FilterTermUser.With(FilterTermPermissions.View, FilterTermPermissions.Edit), _clock);

        var result = await handler.Handle(
            new DeleteFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        gallery.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteTerm_mit_veralteter_Version_meldet_Konflikt()
    {
        var (_, lineOfBusiness, gallery, _, _) = Seed();
        var handler = new DeleteFilterTermHandler(_repository, FilterTermUser.Editor(), _clock);

        var result = await handler.Handle(
            new DeleteFilterTerm(lineOfBusiness.Id.Value, gallery.Id.Value, gallery.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        gallery.IsDeleted.Should().BeFalse();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task DeleteTerm_meldet_nicht_gefunden_fuer_unbekannte_Gruppe_und_unbekannten_oder_geloeschten_Begriff()
    {
        var (_, lineOfBusiness, gallery, _, old) = Seed();
        var handler = new DeleteFilterTermHandler(_repository, FilterTermUser.Editor(), _clock);

        var unknownGroup = await handler.Handle(new DeleteFilterTerm(Guid.NewGuid(), gallery.Id.Value, 0), default);
        var unknownTerm = await handler.Handle(new DeleteFilterTerm(lineOfBusiness.Id.Value, Guid.NewGuid(), 0), default);
        var deletedTerm = await handler.Handle(new DeleteFilterTerm(lineOfBusiness.Id.Value, old.Id.Value, old.Version), default);

        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownTerm.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deletedTerm.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gallery.IsDeleted.Should().BeFalse();
    }

    // ---- Validierung der Eingaben ----------------------------------------

    [Fact]
    public void Validatoren_verlangen_Ids_und_Texte_in_zulaessiger_Laenge()
    {
        var id = Guid.NewGuid();

        new UpdateFilterTermGroupValidator().Validate(new UpdateFilterTermGroup(id, 0, "Kategorie")).IsValid.Should().BeTrue();
        new UpdateFilterTermGroupValidator().Validate(new UpdateFilterTermGroup(Guid.Empty, 0, "Kategorie")).IsValid.Should().BeFalse();
        new UpdateFilterTermGroupValidator().Validate(new UpdateFilterTermGroup(id, 0, string.Empty))
            .Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(FilterTermRules.GroupNameRequiredMessage);
        new UpdateFilterTermGroupValidator()
            .Validate(new UpdateFilterTermGroup(id, 0, new string('x', FilterTermGroup.NameMaxLength + 1))).IsValid.Should().BeFalse();

        new AddFilterTermValidator().Validate(new AddFilterTerm(id, "Galerie")).IsValid.Should().BeTrue();
        new AddFilterTermValidator().Validate(new AddFilterTerm(Guid.Empty, "Galerie")).IsValid.Should().BeFalse();
        new AddFilterTermValidator().Validate(new AddFilterTerm(id, string.Empty))
            .Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(FilterTermRules.TermNameRequiredMessage);
        new AddFilterTermValidator()
            .Validate(new AddFilterTerm(id, new string('x', FilterTerm.NameMaxLength + 1))).IsValid.Should().BeFalse();

        new UpdateFilterTermValidator().Validate(new UpdateFilterTerm(id, id, 0, "Galerie")).IsValid.Should().BeTrue();
        new UpdateFilterTermValidator().Validate(new UpdateFilterTerm(id, Guid.Empty, 0, "Galerie")).IsValid.Should().BeFalse();
        new UpdateFilterTermValidator().Validate(new UpdateFilterTerm(id, id, 0, " ")).IsValid.Should().BeFalse();

        new DeleteFilterTermValidator().Validate(new DeleteFilterTerm(id, id, 0)).IsValid.Should().BeTrue();
        new DeleteFilterTermValidator().Validate(new DeleteFilterTerm(Guid.Empty, id, 0)).IsValid.Should().BeFalse();
    }
}
