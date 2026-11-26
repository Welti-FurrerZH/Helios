using System.Globalization;
using FluentAssertions;
using Helios.Modules.Document.Application.TextBlocks;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Document.Tests.TextBlocks;

public sealed class TextBlockHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Transport = Guid.NewGuid();
    private static readonly Guid Storage = Guid.NewGuid();

    private readonly InMemoryTextBlockGroupRepository _repository = new();
    private readonly TextBlockClock _clock = new(Now);

    /// <summary>
    /// «Allgemein» (Sortierung 10, ohne Bereich) mit «Zahlung» (2), «Einleitung» (1) und dem
    /// gelöschten «Alt»; «Transport» (20, Bereich Transport) mit «Versicherung»; «Lager»
    /// (5, Bereich Lager) ohne Textblock.
    /// </summary>
    private (TextBlockGroup General, TextBlockGroup TransportGroup, TextBlockGroup StorageGroup, TextBlock Payment, TextBlock Intro, TextBlock Old) Seed()
    {
        var general = _repository.Seed(10, "Allgemein", nameFr: "Général");
        var payment = general.AddBlock(
            TextBlockId.New(),
            2,
            new TextBlockTranslations("Zahlung", "Paiement"),
            new TextBlockTranslations("Zahlbar innert 30 Tagen.", "Payable dans les 30 jours."),
            legacyId: 11);
        var intro = general.AddBlock(
            TextBlockId.New(),
            1,
            new TextBlockTranslations("Einleitung"),
            new TextBlockTranslations("Besten Dank für Ihre Anfrage."));
        var old = general.AddBlock(TextBlockId.New(), 0, new TextBlockTranslations("Alt"), new TextBlockTranslations("Veraltet"));
        general.RemoveBlock(old.Id, Now, "test");

        var transport = _repository.Seed(20, "Transport", Transport);
        transport.AddBlock(TextBlockId.New(), 0, new TextBlockTranslations("Versicherung"), new TextBlockTranslations("Versichert nach Wert."));

        var storage = _repository.Seed(5, "Lager", Storage);

        return (general, transport, storage, payment, intro, old);
    }

    private static TextBlockTextsDto Texts(string? de, string? fr = null) => new(de, fr);

    private static string RuleOf(FluentResults.ResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Liste und Einzelabruf der Maske ---------------------------------

    [Fact]
    public async Task List_ohne_Berechtigung_wird_abgelehnt()
    {
        Seed();
        var handler = new ListTextBlockGroupsHandler(_repository, TextBlockUser.With(TextBlockPermissions.Edit));

        var result = await handler.Handle(new ListTextBlockGroups(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sortiert_Gruppen_und_Textbloecke_nach_Sortierung_und_laesst_Geloeschtes_weg()
    {
        var (general, _, _, payment, _, _) = Seed();
        _repository.Remove(_repository.Seed(1, "Gelöschte Gruppe"));
        var handler = new ListTextBlockGroupsHandler(_repository, TextBlockUser.With(TextBlockPermissions.View));

        var result = await handler.Handle(new ListTextBlockGroups(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name.De).Should().Equal("Lager", "Allgemein", "Transport");
        var listed = result.Value[1];
        listed.Id.Should().Be(general.Id.Value);
        listed.DepartmentId.Should().BeNull();
        listed.SortOrder.Should().Be(10);
        listed.Name.Should().Be(new TextBlockTextsDto("Allgemein", "Général", string.Empty, string.Empty));
        listed.Version.Should().Be(general.Version);
        // «Alt» ist gelöscht.
        listed.Blocks.Select(block => block.Title.De).Should().Equal("Einleitung", "Zahlung");
        listed.Blocks[1].Should().Be(new TextBlockDto(
            payment.Id.Value,
            2,
            new TextBlockTextsDto("Zahlung", "Paiement", string.Empty, string.Empty),
            new TextBlockTextsDto("<p>Zahlbar innert 30 Tagen.</p>", "<p>Payable dans les 30 jours.</p>", string.Empty, string.Empty),
            payment.Version));
        result.Value[2].DepartmentId.Should().Be(Transport);
    }

    [Fact]
    public async Task Get_liefert_die_Gruppe_mit_ihren_Textbloecken()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new GetTextBlockGroupHandler(_repository, TextBlockUser.With(TextBlockPermissions.View));

        var result = await handler.Handle(new GetTextBlockGroup(general.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.De.Should().Be("Allgemein");
        result.Value.Blocks.Should().HaveCount(2);
    }

    [Fact]
    public async Task Get_ohne_Berechtigung_wird_abgelehnt()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new GetTextBlockGroupHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new GetTextBlockGroup(general.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_unbekannter_oder_geloeschter_Gruppe_meldet_nicht_gefunden()
    {
        var deleted = _repository.Seed(7, "Gelöschte Gruppe");
        _repository.Remove(deleted);
        var handler = new GetTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var unknown = await handler.Handle(new GetTextBlockGroup(Guid.NewGuid()), default);
        var gone = await handler.Handle(new GetTextBlockGroup(deleted.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesezugriff für andere Masken -----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung_und_liefern_ohne_Angaben_alle_Bereiche_auf_Deutsch()
    {
        var (_, _, _, payment, _, _) = Seed();
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new ListTextBlockOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name).Should().Equal("Lager", "Allgemein", "Transport");
        result.Value[0].Blocks.Should().BeEmpty();
        var general = result.Value[1];
        general.Blocks.Select(block => block.Title).Should().Equal("Einleitung", "Zahlung");
        // Der Text kommt formatiert und zusätzlich als reiner Text.
        general.Blocks[1].Should().Be(
            new TextBlockOptionDto(payment.Id.Value, 2, "Zahlung", "<p>Zahlbar innert 30 Tagen.</p>", "Zahlbar innert 30 Tagen."));
    }

    [Fact]
    public async Task Options_liefern_den_reinen_Text_ohne_die_Formatierung()
    {
        var (_, _, storage, _, _, _) = Seed();
        var formatted = storage.AddBlock(
            TextBlockId.New(),
            1,
            new TextBlockTranslations("Lagergeld"),
            new TextBlockTranslations("<p>Lagergeld <strong>je Monat</strong>, <em>im Voraus</em> zahlbar.</p>"));
        var paragraphs = storage.AddBlock(
            TextBlockId.New(),
            2,
            new TextBlockTranslations("Öffnungszeiten"),
            new TextBlockTranslations("<p>Montag bis Freitag</p><p>8 bis 17 Uhr</p><ul><li>Samstag nach Absprache</li></ul>"));
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new ListTextBlockOptions(Storage), default);

        result.IsSuccess.Should().BeTrue();
        var blocks = result.Value.Single(group => group.Id == storage.Id.Value).Blocks;
        var first = blocks.Single(block => block.Id == formatted.Id.Value);
        first.Text.Should().Be("<p>Lagergeld <strong>je Monat</strong>, <em>im Voraus</em> zahlbar.</p>");
        first.TextPlain.Should().Be("Lagergeld je Monat, im Voraus zahlbar.");
        var second = blocks.Single(block => block.Id == paragraphs.Id.Value);
        second.TextPlain.Should().Be(RichText.ToPlainText(second.Text));
        second.TextPlain.Should().NotContain("<").And.Contain("Montag bis Freitag").And.Contain("8 bis 17 Uhr").And.Contain("Samstag nach Absprache");
    }

    [Fact]
    public async Task Options_greifen_bei_leerem_formatiertem_Text_auf_Deutsch_zurueck()
    {
        var (_, _, storage, _, _, _) = Seed();
        // Die französische Fassung besteht nur aus Elementen ohne sichtbares Zeichen.
        var block = storage.AddBlock(
            TextBlockId.New(),
            1,
            new TextBlockTranslations("Lagergeld", "Frais de stockage"),
            new TextBlockTranslations("<p>Lagergeld je Monat.</p>", "<p><br></p><p>   </p>"));
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new ListTextBlockOptions(Storage, "fr"), default);

        block.TextFr.Should().BeEmpty();
        var option = result.Value.Single(group => group.Id == storage.Id.Value).Blocks.Should().ContainSingle().Which;
        option.Title.Should().Be("Frais de stockage");
        option.Text.Should().Be("<p>Lagergeld je Monat.</p>");
        option.TextPlain.Should().Be("Lagergeld je Monat.");
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_werden_abgelehnt()
    {
        Seed();
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.Anonymous());

        var result = await handler.Handle(new ListTextBlockOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_eines_Bereichs_enthalten_seine_Gruppen_und_die_Gruppen_ohne_Bereich()
    {
        Seed();
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new ListTextBlockOptions(Transport), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(group => group.Name).Should().Equal("Allgemein", "Transport");
        result.Value[0].DepartmentId.Should().BeNull();
        result.Value[1].DepartmentId.Should().Be(Transport);
    }

    [Fact]
    public async Task Options_liefern_die_verlangte_Sprache_und_ersatzweise_Deutsch()
    {
        Seed();
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new ListTextBlockOptions(Language: "FR"), default);

        result.IsSuccess.Should().BeTrue();
        var general = result.Value.Single(group => group.DepartmentId is null);
        general.Name.Should().Be("Général");
        // «Einleitung» hat keine französische Fassung: Titel und Text bleiben deutsch.
        general.Blocks.Select(block => (block.Title, block.Text, block.TextPlain)).Should().Equal(
            ("Einleitung", "<p>Besten Dank für Ihre Anfrage.</p>", "Besten Dank für Ihre Anfrage."),
            ("Paiement", "<p>Payable dans les 30 jours.</p>", "Payable dans les 30 jours."));
    }

    [Fact]
    public async Task Options_lassen_geloeschte_Gruppen_und_Textbloecke_weg()
    {
        var (_, _, _, _, _, old) = Seed();
        var deletedGroup = _repository.Seed(1, "Gelöschte Gruppe");
        deletedGroup.AddBlock(TextBlockId.New(), 0, new TextBlockTranslations("Verwaist"), TextBlockTranslations.None);
        _repository.Remove(deletedGroup);
        var handler = new ListTextBlockOptionsHandler(_repository, TextBlockUser.With());

        var result = await handler.Handle(new ListTextBlockOptions(), default);

        result.Value.Should().HaveCount(3);
        result.Value.SelectMany(group => group.Blocks).Select(block => block.Id).Should().NotContain(old.Id.Value);
        result.Value.SelectMany(group => group.Blocks).Select(block => block.Title).Should().NotContain("Verwaist");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("de", true)]
    [InlineData("IT", true)]
    [InlineData("es", false)]
    [InlineData("deutsch", false)]
    public void Options_pruefen_die_Sprache(string? language, bool valid)
    {
        var validator = new ListTextBlockOptionsValidator();

        validator.Validate(new ListTextBlockOptions(null, language)).IsValid.Should().Be(valid);
    }

    // ---- Gruppe anlegen --------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateTextBlockGroupHandler(_repository, TextBlockUser.With(TextBlockPermissions.View));

        var result = await handler.Handle(new CreateTextBlockGroup(null, 0, Texts("Offerte")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_die_Gruppe_an_und_liefert_ihre_Id()
    {
        var handler = new CreateTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new CreateTextBlockGroup(Transport, 30, Texts(" Offerte ", "Offre")), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Which;
        created.Id.Value.Should().Be(result.Value);
        created.DepartmentId.Should().Be(Transport);
        created.SortOrder.Should().Be(30);
        created.Name.Should().Be("Offerte");
        created.NameFr.Should().Be("Offre");
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_meldet_eine_verletzte_Regel_der_Domaene_mit_ihrem_Namen()
    {
        var handler = new CreateTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new CreateTextBlockGroup(null, 0, Texts("  ")), default);

        RuleOf(result).Should().Be(TextBlockGroup.GroupNameRequiredRule);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public void Create_Validierung_verlangt_den_deutschen_Namen_und_gueltige_Angaben()
    {
        var validator = new CreateTextBlockGroupValidator();

        validator.Validate(new CreateTextBlockGroup(null, 0, Texts("Offerte"))).IsValid.Should().BeTrue();
        validator.Validate(new CreateTextBlockGroup(Transport, TextBlockGroup.SortOrderMax, Texts("Offerte", "Offre"))).IsValid.Should().BeTrue();
        validator.Validate(new CreateTextBlockGroup(null, 0, Texts(null, "Offre"))).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextBlockGroup(null, 0, null!)).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextBlockGroup(null, -1, Texts("Offerte"))).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextBlockGroup(Guid.Empty, 0, Texts("Offerte"))).IsValid.Should().BeFalse();
        validator.Validate(new CreateTextBlockGroup(null, 0, Texts("Offerte", new string('x', TextBlockGroup.NameMaxLength + 1))))
            .IsValid.Should().BeFalse();
    }

    // ---- Gruppe ändern ---------------------------------------------------

    [Fact]
    public async Task Update_aendert_Bereich_Sortierung_und_Namen()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new UpdateTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlockGroup(general.Id.Value, general.Version, Storage, 99, Texts("Standard")), default);

        result.IsSuccess.Should().BeTrue();
        general.DepartmentId.Should().Be(Storage);
        general.SortOrder.Should().Be(99);
        general.Name.Should().Be("Standard");
        general.NameFr.Should().BeEmpty();
        general.ActiveBlocks.Should().HaveCount(2);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new UpdateTextBlockGroupHandler(_repository, TextBlockUser.With(TextBlockPermissions.View, TextBlockPermissions.Delete));

        var result = await handler.Handle(
            new UpdateTextBlockGroup(general.Id.Value, general.Version, null, 10, Texts("Standard")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        general.Name.Should().Be("Allgemein");
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new UpdateTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlockGroup(general.Id.Value, general.Version + 1, null, 10, Texts("Standard")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        general.Name.Should().Be("Allgemein");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_einer_unbekannten_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new UpdateTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new UpdateTextBlockGroup(Guid.NewGuid(), 0, null, 0, Texts("Standard")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_meldet_eine_verletzte_Regel_und_laesst_die_Gruppe_unberuehrt()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new UpdateTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlockGroup(general.Id.Value, general.Version, null, TextBlockGroup.SortOrderMax + 1, Texts("Standard")), default);

        RuleOf(result).Should().Be(TextBlockGroup.SortOrderInvalidRule);
        general.Name.Should().Be("Allgemein");
        general.SortOrder.Should().Be(10);
    }

    // ---- Gruppe löschen --------------------------------------------------

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new DeleteTextBlockGroupHandler(_repository, TextBlockUser.With(TextBlockPermissions.View, TextBlockPermissions.Edit));

        var result = await handler.Handle(new DeleteTextBlockGroup(general.Id.Value, general.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        general.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_loescht_die_Gruppe_logisch_und_ihre_Textbloecke_bleiben_als_Historie()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new DeleteTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new DeleteTextBlockGroup(general.Id.Value, general.Version), default);

        result.IsSuccess.Should().BeTrue();
        general.IsDeleted.Should().BeTrue();
        general.Blocks.Should().HaveCount(3);
        _repository.All.Should().Contain(general);
        (await _repository.ListAsync()).Should().NotContain(general);
    }

    [Fact]
    public async Task Delete_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (general, _, _, _, _, _) = Seed();
        var handler = new DeleteTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new DeleteTextBlockGroup(general.Id.Value, general.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        general.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_einer_unbekannten_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new DeleteTextBlockGroupHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new DeleteTextBlockGroup(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Textblock hinzufügen --------------------------------------------

    [Fact]
    public async Task AddBlock_fuegt_den_Textblock_hinzu_und_liefert_seine_Id()
    {
        var (_, _, storage, _, _, _) = Seed();
        var handler = new AddTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new AddTextBlock(
                storage.Id.Value,
                4,
                Texts("Lagergeld", "Frais de stockage"),
                Texts("<p>Zeile 1</p><p><strong>Zeile 2</strong></p>", "Ligne unique")),
            default);

        result.IsSuccess.Should().BeTrue();
        var added = storage.Blocks.Should().ContainSingle().Which;
        added.Id.Value.Should().Be(result.Value);
        added.SortOrder.Should().Be(4);
        added.Title.Should().Be("Lagergeld");
        added.TitleFr.Should().Be("Frais de stockage");
        // Die Formatierung bleibt; reiner Text als Eingabe wird zu einem Absatz.
        added.Text.Should().Be("<p>Zeile 1</p><p><strong>Zeile 2</strong></p>");
        added.TextFr.Should().Be("<p>Ligne unique</p>");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task AddBlock_speichert_nur_den_geprueften_Text()
    {
        var (_, _, storage, _, _, _) = Seed();
        var handler = new AddTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new AddTextBlock(
                storage.Id.Value,
                0,
                Texts("Lagergeld"),
                Texts("<p class=\"MsoNormal\">Lagergeld<script>alert('x')</script> <b>je Monat</b></p>")),
            default);

        result.IsSuccess.Should().BeTrue();
        var added = storage.Blocks.Should().ContainSingle().Which;
        added.Text.Should().Be("<p>Lagergeld <strong>je Monat</strong></p>");
    }

    [Fact]
    public async Task AddBlock_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var (_, _, storage, _, _, _) = Seed();
        var handler = new AddTextBlockHandler(_repository, TextBlockUser.With(TextBlockPermissions.View));

        var result = await handler.Handle(new AddTextBlock(storage.Id.Value, 0, Texts("Lagergeld"), Texts("Text")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        storage.Blocks.Should().BeEmpty();
    }

    [Fact]
    public async Task AddBlock_in_einer_unbekannten_Gruppe_meldet_nicht_gefunden()
    {
        var handler = new AddTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new AddTextBlock(Guid.NewGuid(), 0, Texts("Lagergeld"), Texts("Text")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task AddBlock_meldet_eine_verletzte_Regel_der_Domaene_mit_ihrem_Namen()
    {
        var (_, _, storage, _, _, _) = Seed();
        var handler = new AddTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(new AddTextBlock(storage.Id.Value, 0, Texts(" "), Texts("Text")), default);

        RuleOf(result).Should().Be(TextBlockGroup.BlockTitleRequiredRule);
        storage.Blocks.Should().BeEmpty();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public void AddBlock_Validierung_verlangt_den_deutschen_Titel_und_begrenzt_die_Laengen()
    {
        var validator = new AddTextBlockValidator();
        var groupId = Guid.NewGuid();

        // Die Höchstlänge des Textes gilt für den gespeicherten, formatierten Text: Ein Absatz kostet
        // sieben Zeichen (<p> und </p>).
        var longestPlain = new string('x', TextBlock.TextMaxLength - "<p></p>".Length);

        validator.Validate(new AddTextBlock(groupId, 0, Texts("Titel"), Texts(null))).IsValid.Should().BeTrue();
        validator.Validate(new AddTextBlock(groupId, 0, Texts("Titel"), Texts(longestPlain))).IsValid.Should().BeTrue();
        validator.Validate(new AddTextBlock(groupId, 0, Texts("Titel"), Texts($"<p>{longestPlain}</p>"))).IsValid.Should().BeTrue();
        validator.Validate(new AddTextBlock(Guid.Empty, 0, Texts("Titel"), Texts("Text"))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextBlock(groupId, 0, Texts(""), Texts("Text"))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextBlock(groupId, 0, Texts(new string('x', TextBlock.TitleMaxLength + 1)), Texts("Text"))).IsValid.Should().BeFalse();
        validator.Validate(new AddTextBlock(groupId, 0, Texts("Titel"), Texts("Text", longestPlain + "x")))
            .IsValid.Should().BeFalse();
        validator.Validate(new AddTextBlock(groupId, 0, Texts("Titel"), Texts("Text", new string('x', TextBlock.TextMaxLength + 1))))
            .IsValid.Should().BeFalse();
        validator.Validate(new AddTextBlock(groupId, TextBlockGroup.SortOrderMax + 1, Texts("Titel"), Texts("Text"))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Die_Validierung_misst_den_Text_nach_der_Pruefung_und_nennt_die_Hoechstlaenge()
    {
        var groupId = Guid.NewGuid();
        var blockId = Guid.NewGuid();

        // Fremdes HTML (z. B. aus Word) ist vor der Prüfung viel länger als der Text, der gespeichert wird.
        var foreign = $"<p style=\"{new string('x', TextBlock.TextMaxLength)}\">kurz</p>";

        new AddTextBlockValidator().Validate(new AddTextBlock(groupId, 0, Texts("Titel"), Texts(foreign))).IsValid.Should().BeTrue();
        new UpdateTextBlockValidator().Validate(new UpdateTextBlock(groupId, blockId, 1, 0, Texts("Titel"), Texts(foreign))).IsValid.Should().BeTrue();

        var tooLong = new UpdateTextBlockValidator().Validate(
            new UpdateTextBlock(groupId, blockId, 1, 0, Texts("Titel"), Texts("Text", new string('x', TextBlock.TextMaxLength + 1))));

        tooLong.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TextBlockRules.TextTooLongMessage);
        TextBlockRules.TextTooLongMessage.Should().Contain(TextBlock.TextMaxLength.ToString(CultureInfo.InvariantCulture));
    }

    // ---- Textblock ändern ------------------------------------------------

    [Fact]
    public async Task UpdateBlock_aendert_Sortierung_Titel_und_Text()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new UpdateTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlock(general.Id.Value, payment.Id.Value, payment.Version, 9, Texts("Zahlungsbedingungen"), Texts("Zahlbar sofort.")),
            default);

        result.IsSuccess.Should().BeTrue();
        payment.SortOrder.Should().Be(9);
        payment.Title.Should().Be("Zahlungsbedingungen");
        payment.TitleFr.Should().BeEmpty();
        payment.Text.Should().Be("<p>Zahlbar sofort.</p>");
        // Eine Sprache, die nicht mitgegeben wird, hat danach keinen eigenen Text mehr.
        payment.TextFr.Should().BeEmpty();
        payment.LegacyId.Should().Be(11);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateBlock_behaelt_die_Formatierung_und_entfernt_Skripte()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new UpdateTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlock(
                general.Id.Value,
                payment.Id.Value,
                payment.Version,
                2,
                Texts("Zahlung"),
                Texts(
                    "<p>Zahlbar <u>sofort</u>.</p><ol><li>Anzahlung</li><li>Rest</li></ol><script>alert(1)</script>",
                    "<p></p>")),
            default);

        result.IsSuccess.Should().BeTrue();
        payment.Text.Should().Be("<p>Zahlbar <u>sofort</u>.</p><ol><li>Anzahlung</li><li>Rest</li></ol>");
        payment.TextFr.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateBlock_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new UpdateTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlock(general.Id.Value, payment.Id.Value, payment.Version + 1, 2, Texts("Neu"), Texts("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        payment.Title.Should().Be("Zahlung");
    }

    [Fact]
    public async Task UpdateBlock_eines_geloeschten_oder_fremden_Textblocks_meldet_nicht_gefunden()
    {
        var (general, transport, _, payment, _, old) = Seed();
        var handler = new UpdateTextBlockHandler(_repository, TextBlockUser.Editor());

        var deleted = await handler.Handle(
            new UpdateTextBlock(general.Id.Value, old.Id.Value, old.Version, 0, Texts("Neu"), Texts("Neu")), default);
        var otherGroup = await handler.Handle(
            new UpdateTextBlock(transport.Id.Value, payment.Id.Value, payment.Version, 0, Texts("Neu"), Texts("Neu")), default);
        var unknownGroup = await handler.Handle(
            new UpdateTextBlock(Guid.NewGuid(), payment.Id.Value, payment.Version, 0, Texts("Neu"), Texts("Neu")), default);

        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownGroup.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        payment.Title.Should().Be("Zahlung");
        old.Title.Should().Be("Alt");
    }

    [Fact]
    public async Task UpdateBlock_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new UpdateTextBlockHandler(_repository, TextBlockUser.With(TextBlockPermissions.View));

        var result = await handler.Handle(
            new UpdateTextBlock(general.Id.Value, payment.Id.Value, payment.Version, 2, Texts("Neu"), Texts("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        payment.Title.Should().Be("Zahlung");
    }

    [Fact]
    public async Task UpdateBlock_meldet_eine_verletzte_Regel_und_laesst_den_Textblock_unberuehrt()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new UpdateTextBlockHandler(_repository, TextBlockUser.Editor());

        var result = await handler.Handle(
            new UpdateTextBlock(
                general.Id.Value,
                payment.Id.Value,
                payment.Version,
                2,
                Texts("Zahlung"),
                Texts(new string('x', TextBlock.TextMaxLength + 1))),
            default);

        RuleOf(result).Should().Be(TextBlockGroup.BlockTextTooLongRule);
        payment.Text.Should().Be("<p>Zahlbar innert 30 Tagen.</p>");
        _repository.Updates.Should().Be(0);
    }

    // ---- Textblock löschen -----------------------------------------------

    [Fact]
    public async Task DeleteBlock_loescht_logisch_mit_Zeit_und_Benutzer()
    {
        var (general, _, _, payment, intro, _) = Seed();
        var handler = new DeleteTextBlockHandler(_repository, TextBlockUser.Editor(), _clock);

        var result = await handler.Handle(new DeleteTextBlock(general.Id.Value, payment.Id.Value, payment.Version), default);

        result.IsSuccess.Should().BeTrue();
        payment.IsDeleted.Should().BeTrue();
        payment.DeletedAt.Should().Be(Now);
        payment.DeletedBy.Should().Be(TextBlockUser.Name);
        general.ActiveBlocks.Should().ContainSingle().Which.Should().BeSameAs(intro);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task DeleteBlock_verlangt_das_Loeschrecht()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new DeleteTextBlockHandler(
            _repository, TextBlockUser.With(TextBlockPermissions.View, TextBlockPermissions.Edit), _clock);

        var result = await handler.Handle(new DeleteTextBlock(general.Id.Value, payment.Id.Value, payment.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        payment.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteBlock_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (general, _, _, payment, _, _) = Seed();
        var handler = new DeleteTextBlockHandler(_repository, TextBlockUser.Editor(), _clock);

        var result = await handler.Handle(new DeleteTextBlock(general.Id.Value, payment.Id.Value, payment.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        payment.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteBlock_eines_bereits_geloeschten_Textblocks_meldet_nicht_gefunden()
    {
        var (general, _, _, _, _, old) = Seed();
        var handler = new DeleteTextBlockHandler(_repository, TextBlockUser.Editor(), _clock);

        var result = await handler.Handle(new DeleteTextBlock(general.Id.Value, old.Id.Value, old.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}
