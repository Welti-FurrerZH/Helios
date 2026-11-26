using FluentAssertions;
using Helios.Modules.Quotation.Application.MailTexts;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.MailTexts;

public sealed class MailTextHandlerTests
{
    private readonly InMemoryMailTextRepository _repository = new();
    private readonly FakeClock _clock = new();

    private async Task<MailText> SeedAsync(
        string name,
        Guid? departmentId = null,
        MailTextUsage usage = MailTextUsage.General,
        int sortOrder = 1,
        params MailTextBlockData[] blocks)
    {
        var mailText = MailText.Create(
            MailTextId.New(),
            new MailTextSettings(departmentId, sortOrder, name, usage, usage == MailTextUsage.QuotationFollowUp ? 14 : 0, 0m),
            blocks);
        await _repository.AddAsync(mailText);
        return mailText;
    }

    private static CreateMailText NewCommand(
        string name = "Offerte Umzug",
        Guid? departmentId = null,
        string usage = MailTextUsageCodes.General,
        int daysBack = 0,
        params MailTextBlockInput[] blocks) =>
        new(departmentId, 1, name, usage, daysBack, 0m, blocks);

    private static UpdateMailText ChangeCommand(
        MailText mailText,
        string name,
        uint? version = null,
        Guid? departmentId = null,
        string usage = MailTextUsageCodes.General,
        int daysBack = 0,
        params MailTextBlockInput[] blocks) =>
        new(mailText.Id.Value, version ?? mailText.Version, departmentId, 1, name, usage, daysBack, 0m, blocks);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateMailTextHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(NewCommand(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Mailtext_mit_Textbloecken_an_und_gibt_die_Id_zurueck()
    {
        var handler = new CreateMailTextHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(
            NewCommand(
                " Offerte Umzug ",
                Sample.Department,
                blocks:
                [
                    Sample.BlockInput(null, 2, Sample.GermanInput("Zweiter", "Text [[Sachbearbeiter]]")),
                    Sample.BlockInput(
                        null,
                        1,
                        Sample.GermanInput("Erster", "<p style=\"color:red\">Guten Tag <b>[[BriefAnrede]]</b></p><script>x()</script>"),
                        new MailTextContentInput("FR", "Premier", null)),
                ]),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Offerte Umzug");
        created.DepartmentId.Should().Be(Sample.Department);
        created.LegacyId.Should().BeNull();
        created.ActiveBlocks.Select(block => block.Title).Should().Equal("Erster", "Zweiter");
        created.ActiveBlocks[0].TitleFr.Should().Be("Premier");
        created.ActiveBlocks[0].BodyFr.Should().BeEmpty();
        created.ActiveBlocks[0].Body.Should().Be(
            "<p>Guten Tag <strong>[[BriefAnrede]]</strong></p>",
            "die Formatierung bleibt, was nicht zum erlaubten Vorrat gehört, entfällt");
        created.ActiveBlocks[1].Body.Should().Be(
            "<p>Text [[Sachbearbeiter]]</p>",
            "reiner Text wird zu einem Absatz, Platzhalter bleiben unverändert");
    }

    [Fact]
    public async Task Create_lehnt_gleichen_Namen_im_selben_Bereich_ab()
    {
        await SeedAsync("Offerte Umzug", Sample.Department);
        var handler = new CreateMailTextHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(NewCommand("  OFFERTE umzug ", Sample.Department), default);
        var other = await handler.Handle(NewCommand("Offerte Umzug", Sample.OtherDepartment), default);

        same.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        other.IsSuccess.Should().BeTrue("derselbe Name ist in einem anderen Bereich zulässig");
        _repository.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task Create_lehnt_zweite_Nachfass_Mail_im_selben_Bereich_ab()
    {
        await SeedAsync("Nachfassen", Sample.Department, MailTextUsage.QuotationFollowUp);
        var handler = new CreateMailTextHandler(_repository, FakeCurrentUser.Editor());

        var same = await handler.Handle(
            NewCommand("Nachfassen 2", Sample.Department, MailTextUsageCodes.QuotationFollowUp, 7, Sample.BlockInput(null, 1, Sample.GermanInput("Titel"))),
            default);
        var other = await handler.Handle(
            NewCommand("Nachfassen", Sample.OtherDepartment, MailTextUsageCodes.QuotationFollowUp, 7, Sample.BlockInput(null, 1, Sample.GermanInput("Titel"))),
            default);

        same.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        other.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateMailTextHandler(_repository, FakeCurrentUser.Editor());

        var tooLong = await handler.Handle(NewCommand(new string('n', MailText.NameMaxLength + 1)), default);
        var unknownUsage = await handler.Handle(NewCommand(usage: "newsletter"), default);
        var unknownLanguage = await handler.Handle(
            NewCommand(blocks: [Sample.BlockInput(null, 1, new MailTextContentInput("es", "Hola", null))]),
            default);

        var error = tooLong.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("quotation.mailtext.name_too_long");
        unknownUsage.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("quotation.mailtext.usage_invalid");
        unknownLanguage.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var mailText = await SeedAsync("Offerte Umzug");
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Reader(), _clock);

        var result = await handler.Handle(ChangeCommand(mailText, "Anders"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        mailText.Name.Should().Be("Offerte Umzug");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Mailtext_und_Textbloecke()
    {
        var mailText = await SeedAsync(
            "Offerte Umzug",
            blocks: [Sample.Block(1, Sample.German("Erster")), Sample.Block(2, Sample.German("Zweiter"))]);
        var first = mailText.ActiveBlocks[0];
        var second = mailText.ActiveBlocks[1];
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            ChangeCommand(
                mailText,
                "Offerte Lager",
                departmentId: Sample.Department,
                blocks:
                [
                    Sample.BlockInput(first.Id.Value, 1, Sample.GermanInput("Erster neu", "Text")),
                    Sample.BlockInput(null, 3, Sample.GermanInput("Dritter")),
                ]),
            default);

        result.IsSuccess.Should().BeTrue();
        mailText.Name.Should().Be("Offerte Lager");
        mailText.DepartmentId.Should().Be(Sample.Department);
        mailText.ActiveBlocks.Select(block => block.Title).Should().Equal("Erster neu", "Dritter");
        second.IsDeleted.Should().BeTrue();
        second.DeletedAt.Should().Be(FakeClock.Now);
        second.DeletedBy.Should().Be("anna");
        mailText.Revision.Should().Be(1);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var mailText = await SeedAsync("Offerte Umzug");
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(ChangeCommand(mailText, "Anders", mailText.Version + 5), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        mailText.Name.Should().Be("Offerte Umzug", "der Mailtext bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_eines_unbekannten_Mailtextes_meldet_nicht_gefunden()
    {
        var mailText = MailText.Create(MailTextId.New(), new MailTextSettings(null, 1, "Nicht gespeichert"));
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(ChangeCommand(mailText, "Anders"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_darf_den_eigenen_Namen_behalten_aber_keinen_fremden_annehmen()
    {
        var mailText = await SeedAsync("Offerte Umzug", Sample.Department);
        await SeedAsync("Offerte Lager", Sample.Department);
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var own = await handler.Handle(ChangeCommand(mailText, "offerte umzug", departmentId: Sample.Department), default);
        var foreign = await handler.Handle(ChangeCommand(mailText, "Offerte Lager", departmentId: Sample.Department), default);

        own.IsSuccess.Should().BeTrue();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        mailText.Name.Should().Be("offerte umzug");
    }

    [Fact]
    public async Task Update_mit_fremdem_Textblock_gibt_Regelverletzung_zurueck()
    {
        var mailText = await SeedAsync("Offerte Umzug", blocks: [Sample.Block(1, Sample.German("Erster"))]);
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            ChangeCommand(mailText, "Anders", blocks: [Sample.BlockInput(Guid.NewGuid(), 1, Sample.GermanInput("Fremd"))]),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("quotation.mailtext.block_unknown");
        mailText.Name.Should().Be("Offerte Umzug");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht()
    {
        var mailText = await SeedAsync("Offerte Umzug");
        var handler = new DeleteMailTextHandler(
            _repository,
            new FakeCurrentUser(MailTextPermissions.View, MailTextPermissions.Edit));

        var result = await handler.Handle(new DeleteMailText(mailText.Id.Value, mailText.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_loescht_den_Mailtext()
    {
        var mailText = await SeedAsync("Offerte Umzug");
        var handler = new DeleteMailTextHandler(_repository, FakeCurrentUser.Editor());

        var result = await handler.Handle(new DeleteMailText(mailText.Id.Value, mailText.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(mailText);
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_oder_unbekannter_Id_wird_abgelehnt()
    {
        var mailText = await SeedAsync("Offerte Umzug");
        var handler = new DeleteMailTextHandler(_repository, FakeCurrentUser.Editor());

        var outdated = await handler.Handle(new DeleteMailText(mailText.Id.Value, mailText.Version + 1), default);
        var unknown = await handler.Handle(new DeleteMailText(Guid.NewGuid(), 0), default);

        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.Removed.Should().BeEmpty();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht_und_sortiert_nach_Sortierung_und_Name()
    {
        await SeedAsync("Zweiter", sortOrder: 2);
        await SeedAsync("b Erster", sortOrder: 1);
        await SeedAsync("A Erster", sortOrder: 1, blocks: [Sample.Block(2, Sample.German("Unten")), Sample.Block(1, Sample.German("Oben", "Text"), Sample.French("Haut"))]);

        var denied = await new ListMailTextsHandler(_repository, FakeCurrentUser.WithoutPermissions()).Handle(new ListMailTexts(), default);
        var result = await new ListMailTextsHandler(_repository, FakeCurrentUser.Reader()).Handle(new ListMailTexts(), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        result.Value.Select(mailText => mailText.Name).Should().Equal("A Erster", "b Erster", "Zweiter");

        var first = result.Value[0];
        first.Usage.Should().Be("general");
        first.Blocks.Select(block => block.SortOrder).Should().Equal(1, 2);
        first.Blocks[0].Texts.Select(text => text.Language).Should().Equal("de", "fr", "it", "en");
        first.Blocks[0].Texts[0].Should().Be(new MailTextContentDto("de", "Oben", "<p>Text</p>"), "die Maske erhält den formatierten Text");
        first.Blocks[0].Texts[1].Should().Be(new MailTextContentDto("fr", "Haut", string.Empty));
    }

    [Fact]
    public async Task List_zeigt_geloeschte_Textbloecke_nicht()
    {
        var mailText = await SeedAsync("Offerte", blocks: [Sample.Block(1, Sample.German("Bleibt")), Sample.Block(2, Sample.German("Geht"))]);
        mailText.RemoveBlock(mailText.ActiveBlocks[1].Id, FakeClock.Now, "anna");

        var result = await new ListMailTextsHandler(_repository, FakeCurrentUser.Reader()).Handle(new ListMailTexts(), default);

        result.Value.Single().Blocks.Select(block => block.Texts[0].Title).Should().Equal("Bleibt");
    }

    [Fact]
    public async Task Get_liefert_den_Mailtext_oder_nicht_gefunden()
    {
        var mailText = await SeedAsync("Offerte Umzug", Sample.Department, MailTextUsage.QuotationFollowUp);
        var handler = new GetMailTextHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetMailText(mailText.Id.Value), default);
        var missing = await handler.Handle(new GetMailText(Guid.NewGuid()), default);
        var denied = await new GetMailTextHandler(_repository, FakeCurrentUser.WithoutPermissions()).Handle(new GetMailText(mailText.Id.Value), default);

        found.Value.Name.Should().Be("Offerte Umzug");
        found.Value.Usage.Should().Be("quotationFollowUp");
        found.Value.DaysBack.Should().Be(14);
        found.Value.DepartmentId.Should().Be(Sample.Department);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Abfragen für andere Masken ---------------------------------------

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        await SeedAsync("Offerte", blocks: [Sample.Block(1, Sample.German("Titel"))]);

        var signedIn = await new ListMailTextOptionsHandler(_repository, FakeCurrentUser.WithoutPermissions()).Handle(new ListMailTextOptions(), default);
        var anonymous = await new ListMailTextOptionsHandler(_repository, FakeCurrentUser.Anonymous()).Handle(new ListMailTextOptions(), default);

        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_filtert_nach_Bereich_und_liefert_die_Sprache_mit_Rueckfall()
    {
        var own = await SeedAsync(
            "Eigener",
            Sample.Department,
            MailTextUsage.QuotationFollowUp,
            1,
            Sample.Block(1, Sample.German("Titel", "Text [[Rabatt]]"), Sample.French("Titre", "<p>Texte <strong>[[Rabatt]]</strong> &amp; plus</p>")),
            Sample.Block(2, Sample.German("Nur deutsch", "<p><em>Nur</em> deutsch</p>"), Sample.French("Seulement le titre", "<p> </p>")));
        await SeedAsync("Ohne Bereich", null, MailTextUsage.General, 2, Sample.Block(1, Sample.German("Allgemein")));
        await SeedAsync("Fremder", Sample.OtherDepartment, MailTextUsage.General, 3, Sample.Block(1, Sample.German("Fremd")));
        await SeedAsync("Ohne Textblock", Sample.Department, MailTextUsage.General, 4);
        var handler = new ListMailTextOptionsHandler(_repository, FakeCurrentUser.WithoutPermissions());

        var all = await handler.Handle(new ListMailTextOptions(), default);
        var french = await handler.Handle(new ListMailTextOptions(Sample.Department, "FR"), default);

        all.Value.Select(option => option.Title).Should().Equal("Titel", "Nur deutsch", "Allgemein", "Fremd");
        all.Value.Should().OnlyContain(option => option.Language == "de");

        french.Value.Select(option => option.Name).Should().Equal("Eigener", "Eigener", "Ohne Bereich");
        var first = french.Value[0];
        first.MailTextId.Should().Be(own.Id.Value);
        first.BlockId.Should().Be(own.ActiveBlocks[0].Id.Value);
        first.Language.Should().Be("fr");
        first.Title.Should().Be("Titre");
        first.Body.Should().Be("<p>Texte <strong>[[Rabatt]]</strong> &amp; plus</p>", "Platzhalter werden hier nicht ersetzt");
        first.BodyPlain.Should().Be("Texte [[Rabatt]] & plus", "der reine Text trägt weder Formatierung noch Maskierung");
        first.IsTranslated.Should().BeTrue();
        first.Usage.Should().Be("quotationFollowUp");
        first.DaysBack.Should().Be(14);

        var second = french.Value[1];
        second.Title.Should().Be("Seulement le titre");
        second.Body.Should().Be("<p><em>Nur</em> deutsch</p>", "ein formatierter Text ohne sichtbares Zeichen fällt auf den deutschen zurück");
        second.BodyPlain.Should().Be("Nur deutsch");
        second.IsTranslated.Should().BeFalse();

        var third = french.Value[2];
        third.Title.Should().Be("Allgemein");
        third.Body.Should().BeEmpty();
        third.BodyPlain.Should().BeEmpty();
    }

    [Fact]
    public async Task Options_lehnt_unbekannte_Sprache_ab()
    {
        var handler = new ListMailTextOptionsHandler(_repository, FakeCurrentUser.WithoutPermissions());

        var result = await handler.Handle(new ListMailTextOptions(null, "es"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Placeholders_liefert_die_bekannten_Platzhalter_fuer_Angemeldete()
    {
        var result = await new ListMailTextPlaceholdersHandler(FakeCurrentUser.WithoutPermissions()).Handle(new ListMailTextPlaceholders(), default);
        var anonymous = await new ListMailTextPlaceholdersHandler(FakeCurrentUser.Anonymous()).Handle(new ListMailTextPlaceholders(), default);

        result.Value.Select(placeholder => placeholder.Token).Should().BeEquivalentTo(
            "[[BriefAnrede]]", "[[Sachbearbeiter]]", "[[TelDirekt]]", "[[EMail]]", "[[Zahlungskondition]]", "[[Rabatt]]");
        result.Value.Single(placeholder => placeholder.Name == "Rabatt").InQuotationMail.Should().BeFalse();
        result.Value.Single(placeholder => placeholder.Name == "Zahlungskondition").InFollowUpMail.Should().BeFalse();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Prüfung vor dem Handler -------------------------------------------

    [Fact]
    public void Validatoren_verlangen_Namen_gueltige_Verwendung_und_Wertebereiche()
    {
        var validator = new CreateMailTextValidator();

        validator.Validate(NewCommand()).IsValid.Should().BeTrue();
        validator.Validate(NewCommand(name: " ")).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Der Name ist erforderlich.");
        validator.Validate(NewCommand(usage: "newsletter")).Errors.Should().ContainSingle()
            .Which.PropertyName.Should().Be(nameof(CreateMailText.Usage));
        validator.Validate(NewCommand(daysBack: -1)).IsValid.Should().BeFalse();
        validator.Validate(NewCommand() with { DiscountPercent = 100.01m }).IsValid.Should().BeFalse();
        validator.Validate(NewCommand() with { SortOrder = -1 }).IsValid.Should().BeFalse();
        validator.Validate(NewCommand(departmentId: Guid.Empty)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validatoren_verlangen_fuer_die_Nachfass_Mail_Bereich_Tage_und_Textblock()
    {
        var validator = new CreateMailTextValidator();
        var block = Sample.BlockInput(null, 1, Sample.GermanInput("Titel"));

        var complete = validator.Validate(NewCommand("Nachfassen", Sample.Department, MailTextUsageCodes.QuotationFollowUp, 14, block));
        var incomplete = validator.Validate(NewCommand("Nachfassen", null, MailTextUsageCodes.QuotationFollowUp, 0));

        complete.IsValid.Should().BeTrue();
        incomplete.Errors.Select(error => error.ErrorMessage).Should().BeEquivalentTo(
            "Für die Nachfass-Mail ist ein Bereich erforderlich.",
            "Für die Nachfass-Mail muss die Anzahl Tage mindestens 1 sein.",
            "Für die Nachfass-Mail ist ein Textblock erforderlich.");
    }

    [Fact]
    public void Validatoren_pruefen_die_Textbloecke()
    {
        var validator = new UpdateMailTextValidator();
        var mailText = MailText.Create(MailTextId.New(), new MailTextSettings(null, 1, "x"));

        var valid = validator.Validate(ChangeCommand(mailText, "x", blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel"), new MailTextContentInput("fr", null, null))]));
        var withoutGermanTitle = validator.Validate(ChangeCommand(mailText, "x", blocks: [Sample.BlockInput(null, 1, Sample.GermanInput(" "), new MailTextContentInput("fr", "Titre", null))]));
        var unknownLanguage = validator.Validate(ChangeCommand(mailText, "x", blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel"), new MailTextContentInput("es", "Hola", null))]));
        var duplicateLanguage = validator.Validate(ChangeCommand(mailText, "x", blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel"), Sample.GermanInput("Titel 2"))]));
        var tooLong = validator.Validate(ChangeCommand(mailText, "x", blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel", new string('b', MailTextBlock.BodyMaxLength + 1)))]));
        var negativeSort = validator.Validate(ChangeCommand(mailText, "x", blocks: [Sample.BlockInput(null, -1, Sample.GermanInput("Titel"))]));
        var withoutId = validator.Validate(ChangeCommand(mailText, "x") with { Id = Guid.Empty });

        valid.IsValid.Should().BeTrue();
        withoutGermanTitle.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Jeder Textblock braucht einen deutschen Titel.");
        unknownLanguage.Errors.Select(error => error.ErrorMessage).Should().Contain("Jede Sprache (de, fr, it, en) darf je Textblock höchstens einmal vorkommen.");
        duplicateLanguage.Errors.Select(error => error.ErrorMessage).Should().Contain("Jede Sprache (de, fr, it, en) darf je Textblock höchstens einmal vorkommen.");
        tooLong.IsValid.Should().BeFalse();
        negativeSort.IsValid.Should().BeFalse();
        withoutId.IsValid.Should().BeFalse();
        new DeleteMailTextValidator().Validate(new DeleteMailText(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validatoren_begrenzen_die_Laenge_des_geprueften_Textes()
    {
        // «<p>» und «</p>» zählen mit: sieben Zeichen.
        const int Markup = 7;
        var validator = new CreateMailTextValidator();

        var fits = validator.Validate(NewCommand(
            blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel", new string('b', MailTextBlock.BodyMaxLength - Markup)))]));
        var tooLong = validator.Validate(NewCommand(
            blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel", new string('b', MailTextBlock.BodyMaxLength - Markup + 1)))]));
        var removedByCheck = validator.Validate(NewCommand(
            blocks: [Sample.BlockInput(null, 1, Sample.GermanInput("Titel", "<p>kurz</p><script>" + new string('x', MailTextBlock.BodyMaxLength) + "</script>"))]));

        fits.IsValid.Should().BeTrue();
        tooLong.Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Der Text darf samt Formatierung höchstens 20000 Zeichen lang sein.");
        removedByCheck.IsValid.Should().BeTrue("was die Prüfung entfernt, zählt nicht zur Länge");
    }

    [Fact]
    public async Task Update_speichert_den_geprueften_formatierten_Text_und_laesst_gleichen_Text_gleich()
    {
        var mailText = await SeedAsync("Offerte Umzug", blocks: [Sample.Block(1, Sample.German("Erster", "alt"))]);
        var block = mailText.ActiveBlocks.Single();
        var handler = new UpdateMailTextHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            ChangeCommand(
                mailText,
                "Offerte Umzug",
                blocks:
                [
                    Sample.BlockInput(
                        block.Id.Value,
                        1,
                        Sample.GermanInput("Erster", "<div><i>Kursiv</i> und <u>unterstrichen</u></div><ol><li>[[Rabatt]] %</li></ol>")),
                ]),
            default);

        result.IsSuccess.Should().BeTrue();
        block.Body.Should().Be("<p><em>Kursiv</em> und <u>unterstrichen</u></p><ol><li>[[Rabatt]] %</li></ol>");

        // Die Maske sendet den Text so zurück, wie sie ihn erhalten hat: Er bleibt, wie er ist.
        var stored = block.Body;
        var again = await handler.Handle(
            ChangeCommand(mailText, "Offerte Umzug", blocks: [Sample.BlockInput(block.Id.Value, 1, Sample.GermanInput("Erster", stored))]),
            default);

        again.IsSuccess.Should().BeTrue();
        block.Body.Should().Be(stored);
    }
}
