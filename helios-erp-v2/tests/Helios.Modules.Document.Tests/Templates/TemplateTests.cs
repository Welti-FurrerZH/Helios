using FluentAssertions;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Tests.Templates;

public sealed class TemplateTests
{
    private static Template NewTemplate() => Template.Create(TemplateId.New(), TemplateSamples.Settings());

    private static string RuleOf(Func<Template> act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    private static string RuleOf(Action act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_bereinigt_sie()
    {
        var department = Guid.NewGuid();
        var contract = Guid.NewGuid();
        var contractBlock = Guid.NewGuid();
        var mailText = Guid.NewGuid();
        var mailTextBlock = Guid.NewGuid();
        var document = Guid.NewGuid();

        var template = Template.Create(
            TemplateId.New(),
            new TemplateSettings(
                department,
                "  Offerte \n Umzug  ",
                TemplateUsage.Quotation,
                " Offerte.lst ",
                contract,
                contractBlock,
                mailText,
                mailTextBlock,
                document,
                new TemplateTexts("<p>Sehr geehrte Damen</p><p>und <strong>Herren</strong></p>", "Mesdames"),
                new TemplateTexts("Werbung"),
                new TemplateTexts(null, null, "Piede"),
                new TemplateTexts("Freundliche Grüsse", null, null, "Kind regards")),
            legacyId: 3,
            legacyTextDocumentId: 81);

        template.DepartmentId.Should().Be(department);
        template.Name.Should().Be("Offerte Umzug");
        template.NameKey.Should().Be("OFFERTE UMZUG");
        template.Usage.Should().Be(TemplateUsage.Quotation);
        template.FileName.Should().Be("Offerte.lst");
        template.ContractId.Should().Be(contract);
        template.ContractBlockId.Should().Be(contractBlock);
        template.MailTextId.Should().Be(mailText);
        template.MailTextBlockId.Should().Be(mailTextBlock);
        template.TextDocumentId.Should().Be(document);
        // Formatierter Text bleibt, wie er ist; reiner Text als Eingabe wird zu einem Absatz.
        template.Body.Should().Be("<p>Sehr geehrte Damen</p><p>und <strong>Herren</strong></p>");
        template.BodyFr.Should().Be("<p>Mesdames</p>");
        template.BodyIt.Should().BeEmpty();
        template.Advertisement.Should().Be("<p>Werbung</p>");
        template.Footer.Should().BeEmpty();
        template.FooterIt.Should().Be("<p>Piede</p>");
        template.Closing.Should().Be("<p>Freundliche Grüsse</p>");
        template.ClosingEn.Should().Be("<p>Kind regards</p>");
        template.LegacyId.Should().Be(3);
        template.LegacyTextDocumentId.Should().Be(81);
        template.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Die_Texte_behalten_die_erlaubte_Formatierung()
    {
        const string body =
            "<p>Besten Dank für Ihre <strong>Anfrage</strong>, <em>gerne</em> offerieren wir <u>wie folgt</u>:</p>" +
            "<ul><li>Umzug</li><li>Lagerung</li></ul>";
        const string closing = "<ol><li>Unterschrift</li><li>Datum</li></ol>";

        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(body: new TemplateTexts(body), closing: new TemplateTexts(null, closing)));

        template.Body.Should().Be(body);
        template.ClosingFr.Should().Be(closing);
    }

    [Fact]
    public void Die_Texte_werden_geprueft_Skripte_und_Attribute_entfallen()
    {
        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(
                body: new TemplateTexts("<p onclick=\"stehlen()\" style=\"color:red\">Hallo <script>alert(1)</script>Welt</p>"),
                advertisement: new TemplateTexts("<p><b>fett</b> und <i>kursiv</i></p>"),
                footer: new TemplateTexts("<script>alert(1)</script>"),
                closing: new TemplateTexts("<p>Grüsse</p><style>p { color: red }</style>")));

        template.Body.Should().Be("<p>Hallo Welt</p>");
        template.Body.Should().NotContain("script").And.NotContain("onclick").And.NotContain("style");
        // Gleichbedeutende Elemente werden auf den erlaubten Vorrat zurückgeführt.
        template.Advertisement.Should().Be("<p><strong>fett</strong> und <em>kursiv</em></p>");
        // Ein Text, von dem nach der Prüfung nichts Sichtbares bleibt, ist leer.
        template.Footer.Should().BeEmpty();
        template.Closing.Should().Be("<p>Grüsse</p>");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<p></p>")]
    [InlineData("<p>   </p>")]
    [InlineData("<p><br></p>")]
    [InlineData("<p></p><p></p>")]
    public void Ein_Text_ohne_sichtbares_Zeichen_wird_leer_gespeichert(string text)
    {
        var template = Template.Create(TemplateId.New(), TemplateSamples.Settings(body: new TemplateTexts("Haupttext", text)));

        template.BodyFr.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  ", "")]
    [InlineData("Freundliche Grüsse", "<p>Freundliche Grüsse</p>")]
    [InlineData("<p>Freundliche <em>Grüsse</em></p>", "<p>Freundliche <em>Grüsse</em></p>")]
    public void NormalizeText_liefert_die_gespeicherte_Form(string? text, string expected)
    {
        var normalized = Template.NormalizeText(text);

        normalized.Should().Be(expected);
        // Die Prüfung ändert geprüften Text nicht mehr.
        Template.NormalizeText(normalized).Should().Be(normalized);
    }

    [Fact]
    public void ReplaceTexts_ersetzt_nur_die_vier_Texte()
    {
        var contract = Guid.NewGuid();
        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(contractId: contract, body: new TemplateTexts("Alt", "Ancien"), closing: new TemplateTexts("Grüsse")),
            legacyId: 3);

        template.ReplaceTexts(
            new TemplateTexts("<p><strong>Neu</strong></p>"),
            new TemplateTexts("Werbung"),
            TemplateTexts.None,
            new TemplateTexts("<p>Grüsse<script>alert(1)</script></p>", null, null, "<p><em>Regards</em></p>"));

        template.Body.Should().Be("<p><strong>Neu</strong></p>");
        // Eine Sprache, die nicht mitgegeben wird, hat danach keinen eigenen Text mehr.
        template.BodyFr.Should().BeEmpty();
        template.Advertisement.Should().Be("<p>Werbung</p>");
        template.Footer.Should().BeEmpty();
        template.Closing.Should().Be("<p>Grüsse</p>");
        template.ClosingEn.Should().Be("<p><em>Regards</em></p>");
        template.Name.Should().Be("Offerte Standard");
        template.FileName.Should().Be("Offerte.lst");
        template.ContractId.Should().Be(contract);
        template.LegacyId.Should().Be(3);
    }

    [Fact]
    public void ReplaceTexts_laesst_bei_einer_Ablehnung_alle_Texte_unberuehrt()
    {
        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(body: new TemplateTexts("Alt"), closing: new TemplateTexts("Grüsse")));

        Action act = () => template.ReplaceTexts(
            new TemplateTexts("Neu"),
            TemplateTexts.None,
            TemplateTexts.None,
            new TemplateTexts("Neu", null, new string('x', Template.TextMaxLength + 1)));

        RuleOf(act).Should().Be(Template.TextTooLongRule);
        template.Body.Should().Be("<p>Alt</p>");
        template.Closing.Should().Be("<p>Grüsse</p>");
    }

    [Fact]
    public void LinkTextDocument_traegt_nur_das_Dokument_nach()
    {
        var document = Guid.NewGuid();
        var template = Template.Create(TemplateId.New(), TemplateSamples.Settings(), legacyId: 3, legacyTextDocumentId: 81);

        template.LinkTextDocument(document);

        template.TextDocumentId.Should().Be(document);
        template.LegacyTextDocumentId.Should().Be(81, "die alte Nummer bleibt daneben erhalten");
        template.Name.Should().Be("Offerte Standard");
        template.FileName.Should().Be("Offerte.lst");
    }

    [Fact]
    public void LinkTextDocument_lehnt_die_leere_Id_ab()
    {
        var template = NewTemplate();

        Action act = () => template.LinkTextDocument(Guid.Empty);

        RuleOf(act).Should().Be(Template.ReferenceInvalidRule);
        template.TextDocumentId.Should().BeNull();
    }

    [Fact]
    public void Create_ohne_Id_wird_abgelehnt()
    {
        var act = () => Template.Create(TemplateId.Empty, TemplateSamples.Settings());

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    public void Create_ohne_Bezeichnung_wird_abgelehnt(string? name)
    {
        var act = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(name: name));

        RuleOf(act).Should().Be(Template.NameRequiredRule);
    }

    [Fact]
    public void Die_Bezeichnung_haelt_die_Hoechstlaenge_ein()
    {
        var longest = new string('x', Template.NameMaxLength);

        Template.Create(TemplateId.New(), TemplateSamples.Settings(name: longest)).Name.Should().Be(longest);
        var act = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(name: longest + "x"));

        RuleOf(act).Should().Be(Template.NameTooLongRule);
    }

    [Fact]
    public void Eine_unbekannte_Verwendung_wird_abgelehnt()
    {
        var act = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(usage: (TemplateUsage)99));

        RuleOf(act).Should().Be(Template.UsageInvalidRule);
    }

    [Fact]
    public void Der_Dateiname_darf_leer_sein()
    {
        Template.Create(TemplateId.New(), TemplateSamples.Settings(fileName: null)).FileName.Should().BeEmpty();
        Template.Create(TemplateId.New(), TemplateSamples.Settings(fileName: "   ")).FileName.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Vorlagen\\Offerte.lst")]
    [InlineData("Vorlagen/Offerte.lst")]
    [InlineData("C:Offerte.lst")]
    [InlineData("Offerte*.lst")]
    [InlineData("Offerte?.lst")]
    [InlineData("Offerte\tneu.lst")]
    public void Ein_Dateiname_mit_Pfad_oder_verbotenen_Zeichen_wird_abgelehnt(string fileName)
    {
        var act = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(fileName: fileName));

        RuleOf(act).Should().Be(Template.FileNameInvalidRule);
        Template.IsValidFileName(fileName).Should().BeFalse();
    }

    [Fact]
    public void Der_Dateiname_haelt_die_Hoechstlaenge_ein()
    {
        var longest = new string('a', Template.FileNameMaxLength);

        Template.IsValidFileName(longest).Should().BeTrue();
        Template.IsValidFileName(longest + "a").Should().BeFalse();
        var act = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(fileName: longest + "a"));

        RuleOf(act).Should().Be(Template.FileNameTooLongRule);
    }

    [Fact]
    public void Eine_leere_Id_als_Verweis_wird_abgelehnt()
    {
        var acts = new Action[]
        {
            () => Template.Create(TemplateId.New(), TemplateSamples.Settings(departmentId: Guid.Empty)),
            () => Template.Create(TemplateId.New(), TemplateSamples.Settings(contractId: Guid.Empty)),
            () => Template.Create(TemplateId.New(), TemplateSamples.Settings(contractId: Guid.NewGuid(), contractBlockId: Guid.Empty)),
            () => Template.Create(TemplateId.New(), TemplateSamples.Settings(mailTextId: Guid.Empty)),
            () => Template.Create(TemplateId.New(), TemplateSamples.Settings(mailTextId: Guid.NewGuid(), mailTextBlockId: Guid.Empty)),
            () => Template.Create(TemplateId.New(), TemplateSamples.Settings(textDocumentId: Guid.Empty)),
        };

        foreach (var act in acts)
        {
            RuleOf(act).Should().Be(Template.ReferenceInvalidRule);
        }
    }

    [Fact]
    public void Ein_Textblock_setzt_seine_Gruppe_voraus()
    {
        var contractBlockOnly = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(contractBlockId: Guid.NewGuid()));
        var mailTextBlockOnly = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(mailTextBlockId: Guid.NewGuid()));

        RuleOf(contractBlockOnly).Should().Be(Template.ContractBlockWithoutContractRule);
        RuleOf(mailTextBlockOnly).Should().Be(Template.MailTextBlockWithoutMailTextRule);
    }

    [Fact]
    public void Vertrag_und_Mailtext_ohne_Textblock_sind_zulaessig()
    {
        var contract = Guid.NewGuid();
        var mailText = Guid.NewGuid();

        var template = Template.Create(TemplateId.New(), TemplateSamples.Settings(contractId: contract, mailTextId: mailText));

        template.ContractId.Should().Be(contract);
        template.ContractBlockId.Should().BeNull();
        template.MailTextId.Should().Be(mailText);
        template.MailTextBlockId.Should().BeNull();
    }

    [Fact]
    public void Ein_Text_haelt_die_Hoechstlaenge_je_Sprache_ein()
    {
        // Die Höchstlänge gilt für die gespeicherte Zeichenkette: Ein Absatz kostet sieben Zeichen (<p> und </p>).
        var longest = new string('x', Template.TextMaxLength - "<p></p>".Length);

        Template.Create(TemplateId.New(), TemplateSamples.Settings(body: new TemplateTexts(longest))).Body.Should().HaveLength(Template.TextMaxLength);
        var body = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(body: new TemplateTexts(longest + "x")));
        var footerFr = () => Template.Create(TemplateId.New(), TemplateSamples.Settings(footer: new TemplateTexts("Fuss", longest + "x")));

        RuleOf(body).Should().Be(Template.TextTooLongRule);
        RuleOf(footerFr).Should().Be(Template.TextTooLongRule);
    }

    [Fact]
    public void Change_ersetzt_alle_Angaben()
    {
        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(
                contractId: Guid.NewGuid(),
                contractBlockId: Guid.NewGuid(),
                body: new TemplateTexts("Alt", "Ancien")),
            legacyId: 5);
        var department = Guid.NewGuid();

        template.Change(TemplateSamples.Settings(
            name: "Rechnung",
            usage: TemplateUsage.Invoice,
            departmentId: department,
            fileName: null,
            body: new TemplateTexts("Neu")));

        template.Name.Should().Be("Rechnung");
        template.NameKey.Should().Be("RECHNUNG");
        template.Usage.Should().Be(TemplateUsage.Invoice);
        template.DepartmentId.Should().Be(department);
        template.FileName.Should().BeEmpty();
        template.ContractId.Should().BeNull();
        template.ContractBlockId.Should().BeNull();
        template.Body.Should().Be("<p>Neu</p>");
        template.BodyFr.Should().BeEmpty();
        template.LegacyId.Should().Be(5);
    }

    [Fact]
    public void Eine_abgelehnte_Aenderung_laesst_die_Vorlage_unberuehrt()
    {
        var template = NewTemplate();

        var act = () => template.Change(TemplateSamples.Settings(name: "Rechnung", usage: TemplateUsage.Invoice, fileName: "a/b.lst"));

        act.Should().Throw<BusinessRuleViolationException>();
        template.Name.Should().Be("Offerte Standard");
        template.Usage.Should().Be(TemplateUsage.Quotation);
        template.FileName.Should().Be("Offerte.lst");
    }

    [Fact]
    public void Texte_liefern_die_Sprache_und_ersatzweise_Deutsch()
    {
        var texts = new TemplateTexts("<p>Grüsse</p>", "<p>Salutations</p>");

        texts.TextIn(LanguageCode.Fr).Should().Be("<p>Salutations</p>");
        texts.TextIn(LanguageCode.It).Should().Be("<p>Grüsse</p>");
        texts.OwnTextIn(LanguageCode.It).Should().BeEmpty();
        TemplateTexts.None.TextIn(LanguageCode.De).Should().BeEmpty();
    }

    [Fact]
    public void Ein_formatierter_Text_ohne_sichtbares_Zeichen_gilt_als_nicht_erfasst()
    {
        // Italienisch und Englisch haben Elemente, aber kein sichtbares Zeichen.
        var texts = new TemplateTexts("<p>Grüsse</p>", "<p>Salutations</p>", "<p></p>", "<p><br></p>");

        texts.TextIn(LanguageCode.De).Should().Be("<p>Grüsse</p>");
        texts.TextIn(LanguageCode.Fr).Should().Be("<p>Salutations</p>");
        texts.TextIn(LanguageCode.It).Should().Be("<p>Grüsse</p>");
        texts.TextIn(LanguageCode.En).Should().Be("<p>Grüsse</p>");
        // Ohne Rückgriff bleibt, was erfasst ist.
        texts.OwnTextIn(LanguageCode.It).Should().Be("<p></p>");
    }

    [Theory]
    [InlineData("general", TemplateUsage.General)]
    [InlineData("quotation", TemplateUsage.Quotation)]
    [InlineData("order", TemplateUsage.Order)]
    [InlineData("invoice", TemplateUsage.Invoice)]
    public void Die_Verwendung_hat_eine_Schreibweise_fuer_die_API(string code, TemplateUsage usage)
    {
        usage.ToCode().Should().Be(code);
        TemplateUsageCodes.TryParse(code, out var parsed).Should().BeTrue();
        parsed.Should().Be(usage);
        TemplateUsageCodes.All.Should().Contain(code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Quotation")]
    [InlineData("offerte")]
    public void Eine_unbekannte_Schreibweise_der_Verwendung_wird_nicht_gelesen(string? code)
    {
        TemplateUsageCodes.TryParse(code, out var parsed).Should().BeFalse();
        parsed.Should().Be(TemplateUsage.General);
    }

    [Theory]
    [InlineData(null, null, true, TemplateUsage.General)]
    [InlineData("", "  ", true, TemplateUsage.General)]
    [InlineData("tblQuotation", "Quotation", true, TemplateUsage.Quotation)]
    [InlineData("TBLORDER", null, true, TemplateUsage.Order)]
    [InlineData(null, "invoice", true, TemplateUsage.Invoice)]
    [InlineData("tblSomething", "Order", true, TemplateUsage.Order)]
    [InlineData("tblProject", "Project", false, TemplateUsage.General)]
    public void Die_Anwendung_des_Altsystems_wird_am_Namen_erkannt(string? table, string? context, bool known, TemplateUsage expected)
    {
        TemplateUsageCodes.TryFromLegacy(table, context, out var usage).Should().Be(known);
        usage.Should().Be(expected);
    }
}
