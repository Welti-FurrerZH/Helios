using System.Globalization;
using FluentAssertions;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Document.Domain.Templates;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Modules.Document.Tests.TextDocuments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Document.Tests.Templates;

public sealed class TemplateHandlerTests
{
    private static readonly Guid Transport = Guid.NewGuid();
    private static readonly Guid Storage = Guid.NewGuid();
    private static readonly Guid Contract = Guid.NewGuid();
    private static readonly Guid ContractBlock = Guid.NewGuid();
    private static readonly Guid MailText = Guid.NewGuid();
    private static readonly Guid MailTextBlock = Guid.NewGuid();

    private readonly InMemoryTemplateRepository _repository = new();

    /// <summary>Die Dokumente der Maske «Dokumente», auf die eine Vorlage verweisen kann.</summary>
    private readonly InMemoryTextDocumentGroupRepository _textDocuments = new();

    /// <summary>Legt in einer neuen Gruppe ein Dokument an und liefert seine Id.</summary>
    private (TextDocumentGroup Group, Guid DocumentId) SeedDocument(string description = "Offerte Umzug deutsch")
    {
        var group = _textDocuments.Seed(1, "Offerten " + description);
        var document = group.AddDocument(TextDocumentId.New(), new TextDocumentData(1, "de", description, null, "Offerte.dot"));
        return (group, document.Id.Value);
    }

    /// <summary>
    /// «Offerte Standard» (Offerte, alle Bereiche, mit Vertrag, Mailtext und Texten),
    /// «Offerte Transport» (Offerte, Bereich Transport), «Rechnung» (Rechnung, Bereich Lager),
    /// «Briefkopf» (alle Dokumente, alle Bereiche).
    /// </summary>
    private (Template Standard, Template TransportQuotation, Template Invoice, Template Letterhead) Seed()
    {
        var standard = _repository.Seed(
            TemplateSamples.Settings(
                contractId: Contract,
                contractBlockId: ContractBlock,
                mailTextId: MailText,
                mailTextBlockId: MailTextBlock,
                body: new TemplateTexts("Besten Dank für Ihre Anfrage.", "Merci de votre demande."),
                closing: new TemplateTexts("Freundliche Grüsse")),
            legacyId: 1);
        var transport = _repository.Seed(TemplateSamples.Settings(name: "Offerte Transport", departmentId: Transport));
        var invoice = _repository.Seed(
            TemplateSamples.Settings(name: "Rechnung", usage: TemplateUsage.Invoice, departmentId: Storage, fileName: "Rechnung.lst"));
        var letterhead = _repository.Seed(TemplateSamples.Settings(name: "Briefkopf", usage: TemplateUsage.General, fileName: null));

        return (standard, transport, invoice, letterhead);
    }

    private static CreateTemplate CreateCommand(
        string name = "Auftrag",
        string usage = TemplateUsageCodes.Order,
        Guid? departmentId = null,
        string? fileName = "Auftrag.lst",
        Guid? contractId = null,
        Guid? contractBlockId = null,
        Guid? mailTextId = null,
        Guid? mailTextBlockId = null,
        Guid? textDocumentId = null,
        TemplateTextsDto? body = null) =>
        new(departmentId, name, usage, fileName, contractId, contractBlockId, mailTextId, mailTextBlockId, textDocumentId, body, null, null, null);

    private static UpdateTemplate UpdateCommand(
        Template template,
        uint? version = null,
        string name = "Geändert",
        string usage = TemplateUsageCodes.Quotation,
        Guid? departmentId = null,
        string? fileName = "Neu.lst",
        TemplateTextsDto? body = null,
        Guid? textDocumentId = null) =>
        new(template.Id.Value, version ?? template.Version, departmentId, name, usage, fileName, null, null, null, null, textDocumentId, body, null, null, null);

    private static string RuleOf(FluentResults.ResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Liste und Einzelabruf der Maske ---------------------------------

    [Fact]
    public async Task List_ohne_Berechtigung_wird_abgelehnt()
    {
        Seed();
        var handler = new ListTemplatesHandler(_repository, TemplateUser.With(TemplatePermissions.Edit));

        var result = await handler.Handle(new ListTemplates(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sortiert_nach_Bezeichnung_und_laesst_Geloeschtes_weg()
    {
        var (standard, _, _, _) = Seed();
        _repository.Remove(_repository.Seed(TemplateSamples.Settings(name: "Alt")));
        var handler = new ListTemplatesHandler(_repository, TemplateUser.With(TemplatePermissions.View));

        var result = await handler.Handle(new ListTemplates(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(template => template.Name).Should().Equal("Briefkopf", "Offerte Standard", "Offerte Transport", "Rechnung");
        result.Value[1].Should().Be(new TemplateDto(
            standard.Id.Value,
            null,
            "Offerte Standard",
            "quotation",
            "Offerte.lst",
            Contract,
            ContractBlock,
            MailText,
            MailTextBlock,
            null,
            null,
            new TemplateTextsDto("<p>Besten Dank für Ihre Anfrage.</p>", "<p>Merci de votre demande.</p>", string.Empty, string.Empty),
            new TemplateTextsDto(string.Empty, string.Empty, string.Empty, string.Empty),
            new TemplateTextsDto(string.Empty, string.Empty, string.Empty, string.Empty),
            new TemplateTextsDto("<p>Freundliche Grüsse</p>", string.Empty, string.Empty, string.Empty),
            1,
            standard.Version));
        result.Value[2].DepartmentId.Should().Be(Transport);
        result.Value[3].Usage.Should().Be("invoice");
    }

    [Fact]
    public async Task Get_liefert_die_Vorlage()
    {
        var (_, _, invoice, _) = Seed();
        var handler = new GetTemplateHandler(_repository, TemplateUser.With(TemplatePermissions.View));

        var result = await handler.Handle(new GetTemplate(invoice.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Rechnung");
        result.Value.FileName.Should().Be("Rechnung.lst");
        result.Value.DepartmentId.Should().Be(Storage);
    }

    [Fact]
    public async Task Get_ohne_Berechtigung_wird_abgelehnt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new GetTemplateHandler(_repository, TemplateUser.With());

        var result = await handler.Handle(new GetTemplate(standard.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_unbekannter_oder_geloeschter_Vorlage_meldet_nicht_gefunden()
    {
        var deleted = _repository.Seed(TemplateSamples.Settings(name: "Alt"));
        _repository.Remove(deleted);
        var handler = new GetTemplateHandler(_repository, TemplateUser.Editor());

        var unknown = await handler.Handle(new GetTemplate(Guid.NewGuid()), default);
        var gone = await handler.Handle(new GetTemplate(deleted.Id.Value), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesezugriff für andere Masken -----------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung_und_liefern_ohne_Angaben_alle_Vorlagen()
    {
        var (standard, _, _, _) = Seed();
        var handler = new ListTemplateOptionsHandler(_repository, TemplateUser.With());

        var result = await handler.Handle(new ListTemplateOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(option => option.Name).Should().Equal("Briefkopf", "Offerte Standard", "Offerte Transport", "Rechnung");
        result.Value[1].Should().Be(new TemplateOptionDto(
            standard.Id.Value, null, "Offerte Standard", "quotation", "Offerte.lst", Contract, ContractBlock, MailText, MailTextBlock, null, 1));
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_werden_abgelehnt()
    {
        Seed();
        var handler = new ListTemplateOptionsHandler(_repository, TemplateUser.Anonymous());

        var result = await handler.Handle(new ListTemplateOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_einer_Verwendung_enthalten_ihre_Vorlagen_und_die_fuer_alle_Dokumente()
    {
        Seed();
        var handler = new ListTemplateOptionsHandler(_repository, TemplateUser.With());

        var quotation = await handler.Handle(new ListTemplateOptions("quotation"), default);
        var order = await handler.Handle(new ListTemplateOptions("order"), default);

        quotation.Value.Select(option => option.Name).Should().Equal("Briefkopf", "Offerte Standard", "Offerte Transport");
        order.Value.Select(option => option.Name).Should().Equal("Briefkopf");
    }

    [Fact]
    public async Task Options_eines_Bereichs_enthalten_seine_Vorlagen_und_die_ohne_Bereich()
    {
        Seed();
        var handler = new ListTemplateOptionsHandler(_repository, TemplateUser.With());

        var transport = await handler.Handle(new ListTemplateOptions("quotation", Transport), default);
        var storage = await handler.Handle(new ListTemplateOptions("quotation", Storage), default);
        var allUsages = await handler.Handle(new ListTemplateOptions(DepartmentId: Storage), default);

        transport.Value.Select(option => option.Name).Should().Equal("Briefkopf", "Offerte Standard", "Offerte Transport");
        storage.Value.Select(option => option.Name).Should().Equal("Briefkopf", "Offerte Standard");
        allUsages.Value.Select(option => option.Name).Should().Equal("Briefkopf", "Offerte Standard", "Rechnung");
    }

    [Fact]
    public async Task Options_lassen_geloeschte_Vorlagen_weg()
    {
        var (standard, _, _, _) = Seed();
        _repository.Remove(standard);
        var handler = new ListTemplateOptionsHandler(_repository, TemplateUser.With());

        var result = await handler.Handle(new ListTemplateOptions("quotation"), default);

        result.Value.Select(option => option.Name).Should().Equal("Briefkopf", "Offerte Transport");
    }

    [Fact]
    public async Task Options_mit_unbekannter_Verwendung_melden_die_Regel()
    {
        Seed();
        var handler = new ListTemplateOptionsHandler(_repository, TemplateUser.With());

        var result = await handler.Handle(new ListTemplateOptions("offerte"), default);

        RuleOf(result).Should().Be(Template.UsageInvalidRule);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("quotation", true)]
    [InlineData("general", true)]
    [InlineData("Quotation", false)]
    [InlineData("offerte", false)]
    public void Options_pruefen_die_Verwendung(string? usage, bool valid)
    {
        var validator = new ListTemplateOptionsValidator();

        validator.Validate(new ListTemplateOptions(usage)).IsValid.Should().Be(valid);
    }

    [Fact]
    public async Task Content_verlangt_nur_eine_Anmeldung_und_liefert_die_Sprache_ersatzweise_Deutsch()
    {
        var (standard, _, _, _) = Seed();
        var handler = new GetTemplateContentHandler(_repository, TemplateUser.With());

        var german = await handler.Handle(new GetTemplateContent(standard.Id.Value), default);
        var french = await handler.Handle(new GetTemplateContent(standard.Id.Value, "FR"), default);

        german.IsSuccess.Should().BeTrue();
        german.Value.Should().Be(new TemplateContentDto(
            standard.Id.Value,
            null,
            "Offerte Standard",
            "quotation",
            "Offerte.lst",
            Contract,
            ContractBlock,
            MailText,
            MailTextBlock,
            null,
            "de",
            "<p>Besten Dank für Ihre Anfrage.</p>",
            string.Empty,
            string.Empty,
            "<p>Freundliche Grüsse</p>",
            "Besten Dank für Ihre Anfrage.",
            string.Empty,
            string.Empty,
            "Freundliche Grüsse"));
        french.Value.Language.Should().Be("fr");
        french.Value.Body.Should().Be("<p>Merci de votre demande.</p>");
        french.Value.BodyPlain.Should().Be("Merci de votre demande.");
        // Die Grussformel hat keine französische Fassung: Sie bleibt deutsch.
        french.Value.Closing.Should().Be("<p>Freundliche Grüsse</p>");
        french.Value.ClosingPlain.Should().Be("Freundliche Grüsse");
    }

    [Fact]
    public async Task Content_liefert_den_reinen_Text_ohne_die_Formatierung()
    {
        var template = _repository.Seed(
            TemplateSamples.Settings(
                name: "Offerte formatiert",
                body: new TemplateTexts("<p>Besten Dank für Ihre <strong>Anfrage</strong>, <em>gerne</em> offerieren wir.</p>"),
                advertisement: new TemplateTexts("<p>Umzug</p><p>Lagerung</p><ul><li>Verpackung</li></ul>"),
                closing: new TemplateTexts("<p><u>Freundliche Grüsse</u></p>")));
        var handler = new GetTemplateContentHandler(_repository, TemplateUser.With());

        var result = await handler.Handle(new GetTemplateContent(template.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var content = result.Value;
        content.Body.Should().Be("<p>Besten Dank für Ihre <strong>Anfrage</strong>, <em>gerne</em> offerieren wir.</p>");
        content.BodyPlain.Should().Be("Besten Dank für Ihre Anfrage, gerne offerieren wir.");
        content.AdvertisementPlain.Should().Be(RichText.ToPlainText(content.Advertisement));
        content.AdvertisementPlain.Should().NotContain("<").And.Contain("Umzug").And.Contain("Lagerung").And.Contain("Verpackung");
        content.Footer.Should().BeEmpty();
        content.FooterPlain.Should().BeEmpty();
        content.ClosingPlain.Should().Be("Freundliche Grüsse");
    }

    [Fact]
    public async Task Content_greift_bei_leerem_formatiertem_Text_auf_Deutsch_zurueck()
    {
        // Die französische Grussformel besteht nur aus Elementen ohne sichtbares Zeichen.
        var template = _repository.Seed(
            TemplateSamples.Settings(
                name: "Offerte zweisprachig",
                body: new TemplateTexts("<p>Besten Dank.</p>", "<p>Merci.</p>"),
                closing: new TemplateTexts("<p>Freundliche Grüsse</p>", "<p><br></p><p>   </p>")));
        var handler = new GetTemplateContentHandler(_repository, TemplateUser.With());

        var french = await handler.Handle(new GetTemplateContent(template.Id.Value, "fr"), default);

        template.ClosingFr.Should().BeEmpty();
        french.Value.Body.Should().Be("<p>Merci.</p>");
        french.Value.Closing.Should().Be("<p>Freundliche Grüsse</p>");
        french.Value.ClosingPlain.Should().Be("Freundliche Grüsse");
    }

    [Fact]
    public async Task Content_ohne_Anmeldung_wird_abgelehnt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new GetTemplateContentHandler(_repository, TemplateUser.Anonymous());

        var result = await handler.Handle(new GetTemplateContent(standard.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Content_einer_unbekannten_Vorlage_meldet_nicht_gefunden()
    {
        var handler = new GetTemplateContentHandler(_repository, TemplateUser.With());

        var result = await handler.Handle(new GetTemplateContent(Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("de", true)]
    [InlineData("IT", true)]
    [InlineData("es", false)]
    public void Content_prueft_die_Sprache(string? language, bool valid)
    {
        var validator = new GetTemplateContentValidator();

        validator.Validate(new GetTemplateContent(Guid.NewGuid(), language)).IsValid.Should().Be(valid);
        validator.Validate(new GetTemplateContent(Guid.Empty, "de")).IsValid.Should().BeFalse();
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateTemplateHandler(_repository, _textDocuments,TemplateUser.With(TemplatePermissions.View));

        var result = await handler.Handle(CreateCommand(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_die_Vorlage_an_und_liefert_ihre_Id()
    {
        var (_, document) = SeedDocument();
        var handler = new CreateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(
            CreateCommand(
                name: "  Auftrag  ",
                departmentId: Transport,
                contractId: Contract,
                contractBlockId: ContractBlock,
                mailTextId: MailText,
                mailTextBlockId: MailTextBlock,
                textDocumentId: document,
                body: new TemplateTextsDto("Auftragsbestätigung", "Confirmation")),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Which;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Auftrag");
        created.Usage.Should().Be(TemplateUsage.Order);
        created.DepartmentId.Should().Be(Transport);
        created.FileName.Should().Be("Auftrag.lst");
        created.ContractId.Should().Be(Contract);
        created.ContractBlockId.Should().Be(ContractBlock);
        created.MailTextId.Should().Be(MailText);
        created.MailTextBlockId.Should().Be(MailTextBlock);
        created.TextDocumentId.Should().Be(document);
        // Reiner Text als Eingabe wird zu einem Absatz des formatierten Textes.
        created.Body.Should().Be("<p>Auftragsbestätigung</p>");
        created.BodyFr.Should().Be("<p>Confirmation</p>");
        created.Advertisement.Should().BeEmpty();
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_speichert_nur_den_geprueften_Text_und_behaelt_die_Formatierung()
    {
        var handler = new CreateTemplateHandler(_repository, _textDocuments, TemplateUser.Editor());

        var result = await handler.Handle(
            CreateCommand(body: new TemplateTextsDto(
                "<p class=\"MsoNormal\">Auftrag<script>alert('x')</script> <b>bestätigt</b></p><ul><li>Umzug</li></ul>",
                "<p></p>")),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Which;
        created.Body.Should().Be("<p>Auftrag <strong>bestätigt</strong></p><ul><li>Umzug</li></ul>");
        created.BodyFr.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_mit_vorhandener_Bezeichnung_fuer_dieselbe_Verwendung_und_denselben_Bereich_meldet_einen_Konflikt()
    {
        Seed();
        var handler = new CreateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(CreateCommand(name: "offerte  STANDARD", usage: "quotation"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.All.Should().HaveCount(4);
    }

    [Fact]
    public async Task Create_erlaubt_dieselbe_Bezeichnung_fuer_einen_anderen_Bereich_oder_eine_andere_Verwendung()
    {
        Seed();
        var handler = new CreateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var otherDepartment = await handler.Handle(CreateCommand(name: "Offerte Standard", usage: "quotation", departmentId: Storage), default);
        var otherUsage = await handler.Handle(CreateCommand(name: "Offerte Standard", usage: "order"), default);

        otherDepartment.IsSuccess.Should().BeTrue();
        otherUsage.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(6);
    }

    [Fact]
    public async Task Create_erlaubt_die_Bezeichnung_einer_geloeschten_Vorlage()
    {
        var (standard, _, _, _) = Seed();
        _repository.Remove(standard);
        var handler = new CreateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(CreateCommand(name: "Offerte Standard", usage: "quotation"), default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Create_meldet_eine_verletzte_Regel_der_Domaene_mit_ihrem_Namen()
    {
        var handler = new CreateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var withoutContract = await handler.Handle(CreateCommand(contractBlockId: ContractBlock), default);
        var unknownUsage = await handler.Handle(CreateCommand(usage: "offerte"), default);

        RuleOf(withoutContract).Should().Be(Template.ContractBlockWithoutContractRule);
        RuleOf(unknownUsage).Should().Be(Template.UsageInvalidRule);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_mit_unbekanntem_oder_geloeschtem_Dokument_meldet_die_Regel()
    {
        var (group, removed) = SeedDocument();
        group.RemoveDocument(TextDocumentId.From(removed), new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero), TemplateUser.Name);
        var (removedGroup, inRemovedGroup) = SeedDocument("Auftrag deutsch");
        _textDocuments.Remove(removedGroup);
        var handler = new CreateTemplateHandler(_repository, _textDocuments, TemplateUser.Editor());

        var unknown = await handler.Handle(CreateCommand(textDocumentId: Guid.NewGuid()), default);
        var deleted = await handler.Handle(CreateCommand(textDocumentId: removed), default);
        var ofDeletedGroup = await handler.Handle(CreateCommand(textDocumentId: inRemovedGroup), default);

        RuleOf(unknown).Should().Be(Template.TextDocumentNotFoundRule);
        RuleOf(deleted).Should().Be(Template.TextDocumentNotFoundRule);
        RuleOf(ofDeletedGroup).Should().Be(Template.TextDocumentNotFoundRule);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_ohne_Dokument_fragt_die_Dokumente_nicht_ab()
    {
        var handler = new CreateTemplateHandler(_repository, _textDocuments, TemplateUser.Editor());

        var result = await handler.Handle(CreateCommand(), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.TextDocumentId.Should().BeNull();
    }

    [Fact]
    public void Create_Validierung_prueft_die_Angaben()
    {
        var validator = new CreateTemplateValidator();

        validator.Validate(CreateCommand()).IsValid.Should().BeTrue();
        validator.Validate(CreateCommand(fileName: null, body: new TemplateTextsDto("Text", null, null, "Text"))).IsValid.Should().BeTrue();
        validator.Validate(CreateCommand(contractId: Contract, contractBlockId: ContractBlock, mailTextId: MailText)).IsValid.Should().BeTrue();

        validator.Validate(CreateCommand(name: "  ")).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(name: new string('x', Template.NameMaxLength + 1))).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(usage: "offerte")).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(fileName: "a\\b.lst")).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(fileName: new string('a', Template.FileNameMaxLength + 1))).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(departmentId: Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(contractId: Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(textDocumentId: Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(contractBlockId: ContractBlock)).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(mailTextBlockId: MailTextBlock)).IsValid.Should().BeFalse();
        validator.Validate(CreateCommand(body: new TemplateTextsDto(null, new string('x', Template.TextMaxLength + 1)))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Die_Validierung_misst_die_Texte_nach_der_Pruefung_und_nennt_die_Hoechstlaenge()
    {
        var validator = new CreateTemplateValidator();

        // Die Höchstlänge gilt für den gespeicherten, formatierten Text: Ein Absatz kostet sieben Zeichen.
        var longestPlain = new string('x', Template.TextMaxLength - "<p></p>".Length);

        // Fremdes HTML (z. B. aus Word) ist vor der Prüfung viel länger als der Text, der gespeichert wird.
        var foreign = $"<p style=\"{new string('x', Template.TextMaxLength)}\">kurz</p>";

        validator.Validate(CreateCommand(body: new TemplateTextsDto(longestPlain))).IsValid.Should().BeTrue();
        validator.Validate(CreateCommand(body: new TemplateTextsDto(foreign))).IsValid.Should().BeTrue();

        var tooLong = validator.Validate(CreateCommand(body: new TemplateTextsDto("Text", null, longestPlain + "x")));

        tooLong.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TemplateRules.TextTooLongMessage);
        TemplateRules.TextTooLongMessage.Should().Contain(Template.TextMaxLength.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Create_Validierung_nennt_das_Feld_der_Bezeichnung()
    {
        var validator = new CreateTemplateValidator();

        var result = validator.Validate(CreateCommand(name: string.Empty));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("Name");
        result.Errors[0].ErrorMessage.Should().Be(TemplateRules.NameRequiredMessage);
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ersetzt_alle_Angaben()
    {
        var (standard, _, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(
            UpdateCommand(standard, name: "Offerte neu", departmentId: Storage, body: new TemplateTextsDto("Neu")), default);

        result.IsSuccess.Should().BeTrue();
        standard.Name.Should().Be("Offerte neu");
        standard.DepartmentId.Should().Be(Storage);
        standard.FileName.Should().Be("Neu.lst");
        standard.ContractId.Should().BeNull();
        standard.MailTextBlockId.Should().BeNull();
        standard.Body.Should().Be("<p>Neu</p>");
        standard.BodyFr.Should().BeEmpty();
        standard.Closing.Should().BeEmpty();
        standard.LegacyId.Should().Be(1);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.With(TemplatePermissions.View, TemplatePermissions.Delete));

        var result = await handler.Handle(UpdateCommand(standard), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        standard.Name.Should().Be("Offerte Standard");
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(UpdateCommand(standard, version: standard.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        standard.Name.Should().Be("Offerte Standard");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_einer_unbekannten_oder_geloeschten_Vorlage_meldet_nicht_gefunden()
    {
        var (standard, _, _, _) = Seed();
        _repository.Remove(standard);
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var gone = await handler.Handle(UpdateCommand(standard), default);
        var unknown = await handler.Handle(
            new UpdateTemplate(Guid.NewGuid(), 0, null, "Neu", "general", null, null, null, null, null, null, null, null, null, null), default);

        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_auf_die_Bezeichnung_einer_anderen_Vorlage_meldet_einen_Konflikt()
    {
        var (standard, transport, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(UpdateCommand(transport, name: "Offerte Standard"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        transport.Name.Should().Be("Offerte Transport");
        standard.Name.Should().Be("Offerte Standard");
    }

    [Fact]
    public async Task Update_darf_die_eigene_Bezeichnung_behalten()
    {
        var (standard, _, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(UpdateCommand(standard, name: "Offerte Standard", fileName: "Offerte2.lst"), default);

        result.IsSuccess.Should().BeTrue();
        standard.FileName.Should().Be("Offerte2.lst");
    }

    [Fact]
    public async Task Update_meldet_eine_verletzte_Regel_und_laesst_die_Vorlage_unberuehrt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments,TemplateUser.Editor());

        var result = await handler.Handle(UpdateCommand(standard, fileName: "a/b.lst"), default);

        RuleOf(result).Should().Be(Template.FileNameInvalidRule);
        standard.Name.Should().Be("Offerte Standard");
        standard.FileName.Should().Be("Offerte.lst");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_setzt_und_leert_das_Dokument()
    {
        var (standard, _, _, _) = Seed();
        var (_, document) = SeedDocument();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments, TemplateUser.Editor());

        var set = await handler.Handle(UpdateCommand(standard, textDocumentId: document), default);
        var afterSet = standard.TextDocumentId;
        var cleared = await handler.Handle(UpdateCommand(standard), default);

        set.IsSuccess.Should().BeTrue();
        afterSet.Should().Be(document);
        cleared.IsSuccess.Should().BeTrue();
        standard.TextDocumentId.Should().BeNull();
    }

    [Fact]
    public async Task Update_auf_ein_unbekanntes_Dokument_meldet_die_Regel_und_laesst_die_Vorlage_unberuehrt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new UpdateTemplateHandler(_repository, _textDocuments, TemplateUser.Editor());

        var result = await handler.Handle(UpdateCommand(standard, textDocumentId: Guid.NewGuid()), default);

        RuleOf(result).Should().Be(Template.TextDocumentNotFoundRule);
        standard.Name.Should().Be("Offerte Standard");
        standard.TextDocumentId.Should().BeNull();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_behaelt_den_Verweis_auf_ein_inzwischen_geloeschtes_Dokument()
    {
        var (group, document) = SeedDocument();
        var (_, other) = SeedDocument("Offerte Umzug französisch");
        var template = _repository.Seed(TemplateSamples.Settings(name: "Mit Dokument", textDocumentId: document));
        group.RemoveDocument(TextDocumentId.From(document), new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.Zero), TemplateUser.Name);
        var handler = new UpdateTemplateHandler(_repository, _textDocuments, TemplateUser.Editor());

        // Der Verweis ändert sich nicht: Die übrigen Angaben lassen sich weiterhin speichern.
        var unchanged = await handler.Handle(UpdateCommand(template, name: "Mit Dokument neu", textDocumentId: document), default);
        var nameAfterFirst = template.Name;
        var documentAfterFirst = template.TextDocumentId;

        // Einmal ersetzt, lässt sich das gelöschte Dokument nicht wieder wählen.
        var replaced = await handler.Handle(UpdateCommand(template, name: "Mit Dokument neu", textDocumentId: other), default);
        var back = await handler.Handle(UpdateCommand(template, name: "Mit Dokument neu", textDocumentId: document), default);

        unchanged.IsSuccess.Should().BeTrue();
        nameAfterFirst.Should().Be("Mit Dokument neu");
        documentAfterFirst.Should().Be(document);
        replaced.IsSuccess.Should().BeTrue();
        RuleOf(back).Should().Be(Template.TextDocumentNotFoundRule);
        template.TextDocumentId.Should().Be(other);
    }

    [Fact]
    public void Update_Validierung_verlangt_die_Id_und_gueltige_Angaben()
    {
        var (standard, _, _, _) = Seed();
        var validator = new UpdateTemplateValidator();

        validator.Validate(UpdateCommand(standard)).IsValid.Should().BeTrue();
        validator.Validate(UpdateCommand(standard, name: " ")).IsValid.Should().BeFalse();
        validator.Validate(UpdateCommand(standard, usage: "x")).IsValid.Should().BeFalse();
        validator.Validate(
            new UpdateTemplate(Guid.Empty, 0, null, "Neu", "general", null, null, null, null, null, null, null, null, null, null))
            .IsValid.Should().BeFalse();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_loescht_die_Vorlage_als_Soft_Delete()
    {
        var (standard, _, _, _) = Seed();
        var handler = new DeleteTemplateHandler(_repository, TemplateUser.Editor());

        var result = await handler.Handle(new DeleteTemplate(standard.Id.Value, standard.Version), default);

        result.IsSuccess.Should().BeTrue();
        standard.IsDeleted.Should().BeTrue();
        standard.DeletedBy.Should().Be(TemplateUser.Name);
        _repository.All.Should().HaveCount(4);
    }

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new DeleteTemplateHandler(_repository, TemplateUser.With(TemplatePermissions.View, TemplatePermissions.Edit));

        var result = await handler.Handle(new DeleteTemplate(standard.Id.Value, standard.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        standard.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (standard, _, _, _) = Seed();
        var handler = new DeleteTemplateHandler(_repository, TemplateUser.Editor());

        var result = await handler.Handle(new DeleteTemplate(standard.Id.Value, standard.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        standard.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_einer_unbekannten_Vorlage_meldet_nicht_gefunden()
    {
        var handler = new DeleteTemplateHandler(_repository, TemplateUser.Editor());

        var result = await handler.Handle(new DeleteTemplate(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public void Delete_Validierung_verlangt_die_Id()
    {
        var validator = new DeleteTemplateValidator();

        validator.Validate(new DeleteTemplate(Guid.NewGuid(), 0)).IsValid.Should().BeTrue();
        validator.Validate(new DeleteTemplate(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }
}
