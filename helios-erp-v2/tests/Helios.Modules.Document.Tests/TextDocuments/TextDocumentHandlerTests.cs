using FluentAssertions;
using Helios.Modules.Document.Application.TextDocuments;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Document.Tests.TextDocuments;

public sealed class TextDocumentHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Transport = Guid.NewGuid();
    private static readonly Guid Storage = Guid.NewGuid();

    private readonly InMemoryTextDocumentGroupRepository _repository = new();
    private readonly TextDocumentClock _clock = new(Now);

    /// <summary>
    /// «Allgemein» (Sortierung 10, ohne Bereich) mit «Brief» (2, ohne Sprache), «Begleitbrief»
    /// (1, fr) und dem gelöschten «Alt»; «Offerten» (20, Bereich Transport) mit «Offerte» (de)
    /// und «Offre» (fr); «Lager» (5, Bereich Lager) ohne Dokument.
    /// </summary>
    private (TextDocumentGroup General, TextDocumentGroup Quotations, TextDocumentGroup StorageGroup, TextDocument Letter, TextDocument Offer) Seed()
    {
        var general = _repository.Seed(10, "Allgemein");
        var letter = general.AddDocument(
            TextDocumentId.New(),
            new TextDocumentData(2, null, "Brief", "Allgemein", "Brief.dot", "X:\\Vorlagen\\Allgemein", "Schacht 1", "Schacht 2"),
            legacyId: 11);
        general.AddDocument(TextDocumentId.New(), new TextDocumentData(1, "fr", "Begleitbrief", null, "Lettre.dot"));
        var old = general.AddDocument(TextDocumentId.New(), new TextDocumentData(0, "de", "Alt", null, "Alt.dot", null, "Alt 1", "Alt 2"));
        general.RemoveDocument(old.Id, Now, "test");

        var quotations = _repository.Seed(20, "Offerten", Transport);
        var offer = quotations.AddDocument(
            TextDocumentId.New(),
            new TextDocumentData(1, "de", "Offerte", "Transport", "Offerte.dot", null, "Briefpapier", "Weiss"));
        quotations.AddDocument(TextDocumentId.New(), new TextDocumentData(2, "fr", "Offre", "Transport", "Offre.dot"));

        var storage = _repository.Seed(5, "Lager", Storage);

        return (general, quotations, storage, letter, offer);
    }

    private static TextDocumentFieldsDto Fields(
        string? description = "Vertrag",
        string? fileName = "Vertrag.dot",
        string? language = "de",
        string? pathPart = null,
        int sortOrder = 3) =>
        new(sortOrder, language, description, pathPart, fileName, null, "S1", "S2");

    private static string RuleOf(FluentResults.ResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Liste und Einzelabruf der Maske ---------------------------------

    [Fact]
    public async Task List_ohne_Berechtigung_wird_abgelehnt()
    {
        Seed();
        var handler = new ListTextDocumentGroupsHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.Edit));

        var result = await handler.Handle(new ListTextDocumentGroups(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sortiert_Gruppen_und_Dokumente_nach_Sortierung_und_laesst_Geloeschtes_weg()
    {
        var (general, _, _, letter, _) = Seed();
        _repository.Remove(_repository.Seed(1, "Gelöschte Gruppe"));
        var handler = new ListTextDocumentGroupsHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View));

        var result = await handler.Handle(new ListTextDocumentGroups(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name).Should().Equal("Lager", "Allgemein", "Offerten");
        var listed = result.Value[1];
        listed.Id.Should().Be(general.Id.Value);
        listed.DepartmentId.Should().BeNull();
        listed.SortOrder.Should().Be(10);
        listed.Version.Should().Be(general.Version);
        // «Alt» ist gelöscht.
        listed.Documents.Select(document => document.Description).Should().Equal("Begleitbrief", "Brief");
        listed.Documents[1].Should().Be(new TextDocumentDto(
            letter.Id.Value,
            2,
            null,
            "Brief",
            "Allgemein",
            "Brief.dot",
            "X:\\Vorlagen\\Allgemein",
            "Schacht 1",
            "Schacht 2",
            letter.Version));
        result.Value[2].DepartmentId.Should().Be(Transport);
    }

    [Fact]
    public async Task Get_liefert_die_Gruppe_mit_ihren_Dokumenten()
    {
        var (general, _, _, _, _) = Seed();
        var handler = new GetTextDocumentGroupHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View));

        var result = await handler.Handle(new GetTextDocumentGroup(general.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Allgemein");
        result.Value.Documents.Should().HaveCount(2);
    }

    [Fact]
    public async Task Get_ohne_Berechtigung_wird_abgelehnt()
    {
        var (general, _, _, _, _) = Seed();
        var handler = new GetTextDocumentGroupHandler(_repository, TextDocumentUser.With());

        var result = await handler.Handle(new GetTextDocumentGroup(general.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_unbekannter_oder_geloeschter_Gruppe_meldet_nicht_gefunden()
    {
        var deleted = _repository.Seed(7, "Gelöschte Gruppe");
        _repository.Remove(deleted);
        var handler = new GetTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var unknown = await handler.Handle(new GetTextDocumentGroup(Guid.NewGuid()), default);
        var gone = await handler.Handle(new GetTextDocumentGroup(deleted.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesezugriff für andere Masken -----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung_und_liefern_ohne_Angaben_alles()
    {
        var (_, _, _, letter, _) = Seed();
        var handler = new ListTextDocumentOptionsHandler(_repository, TextDocumentUser.With());

        var result = await handler.Handle(new ListTextDocumentOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name).Should().Equal("Lager", "Allgemein", "Offerten");
        result.Value[0].Documents.Should().BeEmpty();
        var general = result.Value[1];
        general.Documents.Select(document => document.Description).Should().Equal("Begleitbrief", "Brief");
        general.Documents[1].Should().Be(new TextDocumentOptionDto(
            letter.Id.Value,
            2,
            null,
            "Brief",
            "Allgemein",
            "Brief.dot",
            "Allgemein\\Brief.dot",
            "Schacht 1",
            "Schacht 2"));
        general.Documents[0].RelativePath.Should().Be("Lettre.dot");
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_werden_abgelehnt()
    {
        Seed();
        var handler = new ListTextDocumentOptionsHandler(_repository, TextDocumentUser.Anonymous());

        var result = await handler.Handle(new ListTextDocumentOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_eines_Bereichs_enthalten_seine_Gruppen_und_die_Gruppen_ohne_Bereich()
    {
        Seed();
        var handler = new ListTextDocumentOptionsHandler(_repository, TextDocumentUser.With());

        var result = await handler.Handle(new ListTextDocumentOptions(Transport), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name).Should().Equal("Allgemein", "Offerten");
    }

    [Fact]
    public async Task Options_einer_Sprache_enthalten_ihre_Dokumente_und_die_Dokumente_ohne_Sprache()
    {
        Seed();
        var handler = new ListTextDocumentOptionsHandler(_repository, TextDocumentUser.With());

        var result = await handler.Handle(new ListTextDocumentOptions(Transport, " DE "), default);

        result.IsSuccess.Should().BeTrue();
        // «Begleitbrief» und «Offre» sind französisch; «Brief» gilt für alle Sprachen.
        result.Value[0].Documents.Select(document => document.Description).Should().Equal("Brief");
        result.Value[1].Documents.Select(document => document.Description).Should().Equal("Offerte");
    }

    [Fact]
    public void Options_mit_unbekannter_Sprache_lehnt_die_Validierung_ab()
    {
        var validator = new ListTextDocumentOptionsValidator();

        validator.Validate(new ListTextDocumentOptions(null, "es")).IsValid.Should().BeFalse();
        validator.Validate(new ListTextDocumentOptions(null, "it")).IsValid.Should().BeTrue();
        validator.Validate(new ListTextDocumentOptions()).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Trays_liefert_die_Schaechte_des_Dokuments_mit_diesem_Dateinamen()
    {
        Seed();
        var handler = new FindTextDocumentTraysHandler(_repository, TextDocumentUser.With());

        var result = await handler.Handle(new FindTextDocumentTrays(Transport, " offerte.DOT "), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new TextDocumentTraysDto(true, "Briefpapier", "Weiss"));
    }

    [Fact]
    public async Task Trays_zieht_die_Gruppen_des_Bereichs_den_Gruppen_ohne_Bereich_vor()
    {
        var (general, _, _, _, _) = Seed();
        general.AddDocument(TextDocumentId.New(), new TextDocumentData(0, "de", "Offerte allgemein", null, "Offerte.dot", null, "Allg 1", "Allg 2"));
        var handler = new FindTextDocumentTraysHandler(_repository, TextDocumentUser.With());

        var forTransport = await handler.Handle(new FindTextDocumentTrays(Transport, "Offerte.dot"), default);
        var forStorage = await handler.Handle(new FindTextDocumentTrays(Storage, "Offerte.dot"), default);

        forTransport.Value.FirstPageTray.Should().Be("Briefpapier");
        forStorage.Value.Should().Be(new TextDocumentTraysDto(true, "Allg 1", "Allg 2"));
    }

    [Fact]
    public async Task Trays_beachtet_geloeschte_Dokumente_und_fremde_Bereiche_nicht()
    {
        Seed();
        var handler = new FindTextDocumentTraysHandler(_repository, TextDocumentUser.With());

        var deleted = await handler.Handle(new FindTextDocumentTrays(null, "Alt.dot"), default);
        var otherDepartment = await handler.Handle(new FindTextDocumentTrays(Storage, "Offre.dot"), default);
        var empty = await handler.Handle(new FindTextDocumentTrays(null, "  "), default);

        deleted.Value.Should().Be(TextDocumentTraysDto.None);
        otherDepartment.Value.Should().Be(TextDocumentTraysDto.None);
        empty.Value.Should().Be(TextDocumentTraysDto.None);
    }

    [Fact]
    public async Task Trays_ohne_Anmeldung_werden_abgelehnt()
    {
        Seed();
        var handler = new FindTextDocumentTraysHandler(_repository, TextDocumentUser.Anonymous());

        var result = await handler.Handle(new FindTextDocumentTrays(null, "Offerte.dot"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Gruppe anlegen, ändern, löschen ---------------------------------

    [Fact]
    public async Task CreateGroup_legt_die_Gruppe_an_und_gibt_ihre_Id_zurueck()
    {
        var handler = new CreateTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new CreateTextDocumentGroup(Transport, 30, " Aufträge "), default);

        result.IsSuccess.Should().BeTrue();
        var group = _repository.All.Should().ContainSingle().Subject;
        group.Id.Value.Should().Be(result.Value);
        group.DepartmentId.Should().Be(Transport);
        group.SortOrder.Should().Be(30);
        group.Name.Should().Be("Aufträge");
    }

    [Fact]
    public async Task CreateGroup_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateTextDocumentGroupHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View));

        var result = await handler.Handle(new CreateTextDocumentGroup(null, 1, "Aufträge"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateGroup_meldet_eine_verletzte_Regel_der_Domaene()
    {
        var handler = new CreateTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new CreateTextDocumentGroup(null, 1, "  "), default);

        RuleOf(result).Should().Be(TextDocumentGroup.GroupNameRequiredRule);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public void CreateGroup_Validierung_prueft_Name_Sortierung_und_Bereich()
    {
        var validator = new CreateTextDocumentGroupValidator();

        validator.Validate(new CreateTextDocumentGroup(null, 1, "Aufträge")).IsValid.Should().BeTrue();
        validator.Validate(new CreateTextDocumentGroup(null, 1, "")).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextDocumentGroup(null, -1, "Aufträge")).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextDocumentGroup(Guid.Empty, 1, "Aufträge")).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextDocumentGroup(null, 1, new string('x', TextDocumentGroup.NameMaxLength + 1))).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateGroup_aendert_die_Gruppe()
    {
        var (general, _, _, _, _) = Seed();
        var handler = new UpdateTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new UpdateTextDocumentGroup(general.Id.Value, general.Version, Storage, 11, "Allgemeines"), default);

        result.IsSuccess.Should().BeTrue();
        general.DepartmentId.Should().Be(Storage);
        general.SortOrder.Should().Be(11);
        general.Name.Should().Be("Allgemeines");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateGroup_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (general, _, _, _, _) = Seed();
        var handler = new UpdateTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new UpdateTextDocumentGroup(general.Id.Value, general.Version + 1, null, 11, "Neu"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        general.Name.Should().Be("Allgemein");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task UpdateGroup_ohne_Recht_oder_fuer_unbekannte_Gruppe_wird_abgelehnt()
    {
        var (general, _, _, _, _) = Seed();
        var viewer = new UpdateTextDocumentGroupHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View, TextDocumentPermissions.Delete));
        var editor = new UpdateTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var forbidden = await viewer.Handle(new UpdateTextDocumentGroup(general.Id.Value, general.Version, null, 11, "Neu"), default);
        var unknown = await editor.Handle(new UpdateTextDocumentGroup(Guid.NewGuid(), 0, null, 11, "Neu"), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task UpdateGroup_meldet_eine_verletzte_Regel_und_laesst_die_Gruppe_unberuehrt()
    {
        var (general, _, _, _, _) = Seed();
        var handler = new UpdateTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new UpdateTextDocumentGroup(general.Id.Value, general.Version, null, TextDocumentGroup.SortOrderMax + 1, "Neu"), default);

        RuleOf(result).Should().Be(TextDocumentGroup.SortOrderInvalidRule);
        general.Name.Should().Be("Allgemein");
    }

    [Fact]
    public async Task DeleteGroup_loescht_die_Gruppe_und_behaelt_ihre_Dokumente()
    {
        var (general, _, _, _, _) = Seed();
        var handler = new DeleteTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new DeleteTextDocumentGroup(general.Id.Value, general.Version), default);

        result.IsSuccess.Should().BeTrue();
        general.IsDeleted.Should().BeTrue();
        general.Documents.Should().HaveCount(3);
        (await _repository.ExistsAsync(general.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task DeleteGroup_verlangt_das_Loeschrecht_und_die_aktuelle_Versionsmarke()
    {
        var (general, _, _, _, _) = Seed();
        var withoutDelete = new DeleteTextDocumentGroupHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View, TextDocumentPermissions.Edit));
        var editor = new DeleteTextDocumentGroupHandler(_repository, TextDocumentUser.Editor());

        var forbidden = await withoutDelete.Handle(new DeleteTextDocumentGroup(general.Id.Value, general.Version), default);
        var conflict = await editor.Handle(new DeleteTextDocumentGroup(general.Id.Value, general.Version + 1), default);
        var unknown = await editor.Handle(new DeleteTextDocumentGroup(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        general.IsDeleted.Should().BeFalse();
    }

    // ---- Dokument hinzufügen, ändern, löschen ----------------------------

    [Fact]
    public async Task AddDocument_fuegt_das_Dokument_der_Gruppe_hinzu()
    {
        var (_, _, storage, _, _) = Seed();
        var handler = new AddTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new AddTextDocument(storage.Id.Value, Fields(pathPart: "Lager/Verträge")), default);

        result.IsSuccess.Should().BeTrue();
        var document = storage.ActiveDocuments.Should().ContainSingle().Subject;
        document.Id.Value.Should().Be(result.Value);
        document.SortOrder.Should().Be(3);
        document.Language.Should().Be("de");
        document.Description.Should().Be("Vertrag");
        document.PathPart.Should().Be("Lager\\Verträge");
        document.FileName.Should().Be("Vertrag.dot");
        document.FirstPageTray.Should().Be("S1");
        document.OtherPagesTray.Should().Be("S2");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task AddDocument_ohne_Recht_oder_in_unbekannter_Gruppe_wird_abgelehnt()
    {
        var (_, _, storage, _, _) = Seed();
        var viewer = new AddTextDocumentHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View));
        var editor = new AddTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var forbidden = await viewer.Handle(new AddTextDocument(storage.Id.Value, Fields()), default);
        var unknown = await editor.Handle(new AddTextDocument(Guid.NewGuid(), Fields()), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        storage.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task AddDocument_meldet_eine_verletzte_Regel_der_Domaene()
    {
        var (_, _, storage, _, _) = Seed();
        var handler = new AddTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(new AddTextDocument(storage.Id.Value, Fields(pathPart: "..\\Geheim")), default);

        RuleOf(result).Should().Be(TextDocumentGroup.PathPartInvalidRule);
        storage.Documents.Should().BeEmpty();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public void AddDocument_Validierung_prueft_die_Angaben_des_Dokuments()
    {
        var validator = new AddTextDocumentValidator();
        var groupId = Guid.NewGuid();

        validator.Validate(new AddTextDocument(groupId, Fields())).IsValid.Should().BeTrue();
        validator.Validate(new AddTextDocument(groupId, Fields(language: null))).IsValid.Should().BeTrue();
        validator.Validate(new AddTextDocument(Guid.Empty, Fields())).IsValid.Should().BeFalse();
        validator.Validate(new AddTextDocument(groupId, null!)).IsValid.Should().BeFalse();
        validator.Validate(new AddTextDocument(groupId, Fields(description: ""))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextDocument(groupId, Fields(fileName: null))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextDocument(groupId, Fields(language: "es"))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextDocument(groupId, Fields(sortOrder: -1))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextDocument(groupId, Fields(pathPart: new string('x', TextDocument.PathPartMaxLength + 1)))).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateDocument_aendert_das_Dokument()
    {
        var (general, _, _, letter, _) = Seed();
        var handler = new UpdateTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(
            new UpdateTextDocument(general.Id.Value, letter.Id.Value, letter.Version, Fields("Brief neu", "BriefNeu.dot", "en")),
            default);

        result.IsSuccess.Should().BeTrue();
        letter.Description.Should().Be("Brief neu");
        letter.FileName.Should().Be("BriefNeu.dot");
        letter.Language.Should().Be("en");
        letter.PathPart.Should().BeEmpty();
        letter.SourceDirectory.Should().BeEmpty();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateDocument_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (general, _, _, letter, _) = Seed();
        var handler = new UpdateTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(
            new UpdateTextDocument(general.Id.Value, letter.Id.Value, letter.Version + 1, Fields()),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        letter.Description.Should().Be("Brief");
    }

    [Fact]
    public async Task UpdateDocument_unbekannt_geloescht_oder_in_anderer_Gruppe_meldet_nicht_gefunden()
    {
        var (general, quotations, _, letter, _) = Seed();
        var old = general.Documents.Single(document => document.IsDeleted);
        var handler = new UpdateTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var unknownGroup = await handler.Handle(new UpdateTextDocument(Guid.NewGuid(), letter.Id.Value, letter.Version, Fields()), default);
        var unknownDocument = await handler.Handle(new UpdateTextDocument(general.Id.Value, Guid.NewGuid(), 0, Fields()), default);
        var deleted = await handler.Handle(new UpdateTextDocument(general.Id.Value, old.Id.Value, old.Version, Fields()), default);
        var otherGroup = await handler.Handle(new UpdateTextDocument(quotations.Id.Value, letter.Id.Value, letter.Version, Fields()), default);

        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownDocument.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task UpdateDocument_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var (general, _, _, letter, _) = Seed();
        var handler = new UpdateTextDocumentHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View));

        var result = await handler.Handle(new UpdateTextDocument(general.Id.Value, letter.Id.Value, letter.Version, Fields()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task UpdateDocument_meldet_eine_verletzte_Regel_und_laesst_das_Dokument_unberuehrt()
    {
        var (general, _, _, letter, _) = Seed();
        var handler = new UpdateTextDocumentHandler(_repository, TextDocumentUser.Editor());

        var result = await handler.Handle(
            new UpdateTextDocument(general.Id.Value, letter.Id.Value, letter.Version, Fields(fileName: "a\\b.dot")),
            default);

        RuleOf(result).Should().Be(TextDocumentGroup.FileNameInvalidRule);
        letter.FileName.Should().Be("Brief.dot");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task DeleteDocument_loescht_das_Dokument_mit_Zeit_und_Benutzer()
    {
        var (general, _, _, letter, _) = Seed();
        var handler = new DeleteTextDocumentHandler(_repository, TextDocumentUser.Editor(), _clock);

        var result = await handler.Handle(new DeleteTextDocument(general.Id.Value, letter.Id.Value, letter.Version), default);

        result.IsSuccess.Should().BeTrue();
        letter.IsDeleted.Should().BeTrue();
        letter.DeletedAt.Should().Be(Now);
        letter.DeletedBy.Should().Be(TextDocumentUser.Name);
        general.ActiveDocuments.Should().ContainSingle();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task DeleteDocument_verlangt_das_Loeschrecht_und_die_aktuelle_Versionsmarke()
    {
        var (general, _, _, letter, _) = Seed();
        var withoutDelete = new DeleteTextDocumentHandler(_repository, TextDocumentUser.With(TextDocumentPermissions.View, TextDocumentPermissions.Edit), _clock);
        var editor = new DeleteTextDocumentHandler(_repository, TextDocumentUser.Editor(), _clock);

        var forbidden = await withoutDelete.Handle(new DeleteTextDocument(general.Id.Value, letter.Id.Value, letter.Version), default);
        var conflict = await editor.Handle(new DeleteTextDocument(general.Id.Value, letter.Id.Value, letter.Version + 1), default);
        var unknown = await editor.Handle(new DeleteTextDocument(general.Id.Value, Guid.NewGuid(), 0), default);
        var unknownGroup = await editor.Handle(new DeleteTextDocument(Guid.NewGuid(), letter.Id.Value, letter.Version), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        letter.IsDeleted.Should().BeFalse();
    }
}
