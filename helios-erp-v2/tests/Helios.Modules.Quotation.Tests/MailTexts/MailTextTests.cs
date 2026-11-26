using FluentAssertions;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Tests.MailTexts;

public sealed class MailTextTests
{
    private static readonly DateTimeOffset Now = FakeClock.Now;

    private static MailText NewMailText(params MailTextBlockData[] blocks) =>
        MailText.Create(MailTextId.New(), new MailTextSettings(Sample.Department, 1, "Offerte Umzug"), blocks);

    [Fact]
    public void Create_uebernimmt_Angaben_und_Textbloecke()
    {
        var mailText = MailText.Create(
            MailTextId.New(),
            new MailTextSettings(Sample.Department, 2, "  Offerte   Umzug ", MailTextUsage.QuotationFollowUp, 14, 5.005m),
            [Sample.Block(1, Sample.German(" Ihre  Offerte ", "<p>Guten Tag</p><p>[[BriefAnrede]]</p>"), Sample.French("Votre offre", "Bonjour"))],
            legacyId: 7);

        mailText.DepartmentId.Should().Be(Sample.Department);
        mailText.SortOrder.Should().Be(2);
        mailText.Name.Should().Be("Offerte Umzug");
        mailText.Usage.Should().Be(MailTextUsage.QuotationFollowUp);
        mailText.DaysBack.Should().Be(14);
        mailText.DiscountPercent.Should().Be(5.01m);
        mailText.LegacyId.Should().Be(7);
        mailText.Revision.Should().Be(0);

        var block = mailText.ActiveBlocks.Should().ContainSingle().Subject;
        block.Title.Should().Be("Ihre Offerte");
        block.Body.Should().Be("<p>Guten Tag</p><p>[[BriefAnrede]]</p>");
        block.TitleFr.Should().Be("Votre offre");
        block.BodyFr.Should().Be("<p>Bonjour</p>", "reiner Text als Eingabe wird zu einem Absatz");
        block.TitleIt.Should().BeEmpty();
        block.BodyIt.Should().BeEmpty();
        block.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_Id_wird_abgelehnt()
    {
        var act = () => MailText.Create(MailTextId.Empty, new MailTextSettings(null, 0, "x"));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leeren_Namen_und_fehlenden_Bereich_fuer_Altdaten()
    {
        var mailText = MailText.Create(MailTextId.New(), new MailTextSettings(null, 0, null));

        mailText.Name.Should().BeEmpty();
        mailText.DepartmentId.Should().BeNull();
        mailText.Blocks.Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1, 0, 0, "quotation.mailtext.sort_order_negative")]
    [InlineData(0, -1, 0, "quotation.mailtext.days_back_out_of_range")]
    [InlineData(0, 3651, 0, "quotation.mailtext.days_back_out_of_range")]
    [InlineData(0, 0, -1, "quotation.mailtext.discount_out_of_range")]
    [InlineData(0, 0, 101, "quotation.mailtext.discount_out_of_range")]
    public void Create_prueft_Wertebereiche(int sortOrder, int daysBack, int discount, string rule)
    {
        var act = () => MailText.Create(
            MailTextId.New(),
            new MailTextSettings(null, sortOrder, "x", MailTextUsage.General, daysBack, discount));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
    }

    [Fact]
    public void Create_lehnt_zu_langen_Namen_leeren_Bereich_und_unbekannte_Verwendung_ab()
    {
        var tooLong = () => MailText.Create(MailTextId.New(), new MailTextSettings(null, 0, new string('n', MailText.NameMaxLength + 1)));
        var emptyDepartment = () => MailText.Create(MailTextId.New(), new MailTextSettings(Guid.Empty, 0, "x"));
        var unknownUsage = () => MailText.Create(MailTextId.New(), new MailTextSettings(null, 0, "x", (MailTextUsage)3));

        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.name_too_long");
        emptyDepartment.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.department_invalid");
        unknownUsage.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.usage_invalid");
    }

    [Fact]
    public void Textblock_prueft_Laengen_Sortierung_und_doppelte_Sprache()
    {
        var titleTooLong = () => NewMailText(Sample.Block(1, Sample.German(new string('t', MailTextBlock.TitleMaxLength + 1))));
        var bodyTooLong = () => NewMailText(Sample.Block(1, Sample.German("Titel", new string('b', MailTextBlock.BodyMaxLength + 1))));
        var negativeSort = () => NewMailText(Sample.Block(-1, Sample.German("Titel")));
        var duplicateLanguage = () => NewMailText(Sample.Block(1, Sample.German("a"), Sample.German("b")));

        titleTooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.title_too_long");
        bodyTooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.body_too_long");
        negativeSort.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.block_sort_order_negative");
        duplicateLanguage.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.language_duplicate");
    }

    // ---- Text der Mail: formatierter Text ----------------------------------

    [Fact]
    public void Die_Hoechstlaenge_des_Textes_gilt_fuer_die_gespeicherte_Zeichenkette()
    {
        // Die Elemente des Absatzes zählen mit: «<p>» und «</p>» sind sieben Zeichen.
        const int Markup = 7;

        var fits = NewMailText(Sample.Block(1, Sample.German("Titel", new string('b', MailTextBlock.BodyMaxLength - Markup)))).ActiveBlocks.Single();
        var tooLong = () => NewMailText(Sample.Block(1, Sample.German("Titel", new string('b', MailTextBlock.BodyMaxLength - Markup + 1))));

        fits.Body.Length.Should().Be(MailTextBlock.BodyMaxLength);
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.body_too_long");
    }

    [Fact]
    public void Text_behaelt_die_erlaubte_Formatierung_und_die_Platzhalter()
    {
        const string body =
            "<p>[[BriefAnrede]]</p>"
            + "<p><strong>Fett</strong>, <em>kursiv</em> und <u>unterstrichen</u>: [[Unbekannt]] [[ kein Platzhalter ]]</p>"
            + "<ul><li>Rabatt [[Rabatt]] %</li></ul>"
            + "<ol><li>Erstens</li><li>Zweitens</li></ol>";

        var block = NewMailText(Sample.Block(1, Sample.German("Titel", body))).ActiveBlocks.Single();

        block.Body.Should().Be(body, "Platzhalter sind gewöhnlicher Text und bleiben beim Speichern unverändert");
    }

    [Fact]
    public void Text_wird_geprueft_Skript_und_Attribute_entfallen()
    {
        var block = NewMailText(Sample.Block(
            1,
            Sample.German("Titel", "<p class=\"x\" onclick=\"y()\">Guten Tag <b>[[BriefAnrede]]</b></p><script>alert('x')</script>"))).ActiveBlocks.Single();

        block.Body.Should().Be("<p>Guten Tag <strong>[[BriefAnrede]]</strong></p>");
        block.Body.Should().NotContain("script").And.NotContain("alert").And.NotContain("onclick").And.NotContain("class");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t ")]
    [InlineData("<p></p>")]
    [InlineData("<p> </p><p><br></p>")]
    public void Text_ohne_sichtbares_Zeichen_wird_leer(string body)
    {
        var block = NewMailText(Sample.Block(1, Sample.German("Titel", body))).ActiveBlocks.Single();

        block.Body.Should().BeEmpty();
    }

    [Fact]
    public void Titel_bleibt_reiner_Text()
    {
        var block = NewMailText(Sample.Block(1, Sample.German("Offerte <b>A & B</b> [[Rabatt]] %", "Text"))).ActiveBlocks.Single();

        block.Title.Should().Be("Offerte <b>A & B</b> [[Rabatt]] %", "der Titel wird zum Betreff und ist kein HTML");
    }

    [Fact]
    public void NormalizeBody_ist_die_gespeicherte_Form_und_aendert_sie_nicht_noch_einmal()
    {
        var stored = MailTextBlock.NormalizeBody("<div>Guten Tag</div><p>Freundliche <i>Grüsse</i></p>");

        stored.Should().Be("<p>Guten Tag</p><p>Freundliche <em>Grüsse</em></p>");
        MailTextBlock.NormalizeBody(stored).Should().Be(stored);
        MailTextBlock.NormalizeBody(null).Should().BeEmpty();
    }

    [Fact]
    public void ContentIn_faellt_je_Feld_auf_Deutsch_zurueck()
    {
        var block = NewMailText(Sample.Block(1, Sample.German("Titel", "Text"), Sample.French("Titre"))).ActiveBlocks.Single();

        block.ContentIn(LanguageCode.Fr).Should().Be(new MailTextContent(LanguageCode.Fr, "Titre", "<p>Text</p>"));
        block.OwnContentIn(LanguageCode.Fr).Should().Be(new MailTextContent(LanguageCode.Fr, "Titre", string.Empty));
        block.ContentIn(LanguageCode.En).Should().Be(new MailTextContent(LanguageCode.En, "Titel", "<p>Text</p>"));
        block.GetTexts().Select(text => text.Language.Value).Should().Equal("de", "fr", "it", "en");
    }

    [Fact]
    public void ContentIn_nimmt_den_deutschen_Text_wenn_der_formatierte_Text_der_Sprache_leer_ist()
    {
        var block = NewMailText(Sample.Block(
            1,
            Sample.German("Titel", "<p><strong>Deutsch</strong></p>"),
            Sample.French("Titre", "<p> </p><p><br></p>"),
            new MailTextContent(LanguageCode.It, string.Empty, "<p>Italiano</p>"))).ActiveBlocks.Single();

        block.ContentIn(LanguageCode.Fr).Should().Be(new MailTextContent(LanguageCode.Fr, "Titre", "<p><strong>Deutsch</strong></p>"));
        block.ContentIn(LanguageCode.It).Should().Be(new MailTextContent(LanguageCode.It, "Titel", "<p>Italiano</p>"));
        block.OwnContentIn(LanguageCode.Fr).Body.Should().BeEmpty();
    }

    // ---- Texte ersetzen (Datenübernahme) -----------------------------------

    [Fact]
    public void ReplaceBlockBodies_ersetzt_nur_die_genannten_Texte()
    {
        var mailText = NewMailText(Sample.Block(4, Sample.German("Titel", "alt"), Sample.French("Titre", "ancien")));
        var block = mailText.ActiveBlocks.Single();

        var changed = mailText.ReplaceBlockBodies(
            block.Id,
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p><strong>neu</strong> [[BriefAnrede]]</p>" });

        changed.Should().BeTrue();
        block.Body.Should().Be("<p><strong>neu</strong> [[BriefAnrede]]</p>");
        block.Title.Should().Be("Titel");
        block.SortOrder.Should().Be(4);
        block.TitleFr.Should().Be("Titre");
        block.BodyFr.Should().Be("<p>ancien</p>", "eine nicht genannte Sprache behält ihren Text");
        mailText.Revision.Should().Be(1);
    }

    [Fact]
    public void ReplaceBlockBodies_ohne_Unterschied_laesst_den_Mailtext_unberuehrt()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Titel", "<p><em>gleich</em></p>")));
        var block = mailText.ActiveBlocks.Single();

        var changed = mailText.ReplaceBlockBodies(
            block.Id,
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p><i>gleich</i></p>", [LanguageCode.En] = "<p></p>" });

        changed.Should().BeFalse("der geprüfte Text entspricht dem gespeicherten");
        mailText.Revision.Should().Be(0);
    }

    [Fact]
    public void ReplaceBlockBodies_erreicht_auch_geloeschte_Textbloecke()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Titel", "alt")));
        var block = mailText.ActiveBlocks.Single();
        mailText.RemoveBlock(block.Id, Now, "anna");

        var changed = mailText.ReplaceBlockBodies(
            block.Id,
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p><u>neu</u></p>" });

        changed.Should().BeTrue();
        block.Body.Should().Be("<p><u>neu</u></p>");
        block.IsDeleted.Should().BeTrue("das Ersetzen der Texte stellt den Textblock nicht wieder her");
    }

    [Fact]
    public void ReplaceBlockBodies_prueft_Laenge_und_Zugehoerigkeit_und_aendert_dann_nichts()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Titel", "alt")));
        var block = mailText.ActiveBlocks.Single();

        var tooLong = () => mailText.ReplaceBlockBodies(
            block.Id,
            new Dictionary<LanguageCode, string>
            {
                [LanguageCode.De] = "<p>neu</p>",
                [LanguageCode.En] = new string('b', MailTextBlock.BodyMaxLength + 1),
            });
        var foreign = () => mailText.ReplaceBlockBodies(
            MailTextBlockId.New(),
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p>neu</p>" });

        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.body_too_long");
        foreign.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.block_unknown");
        block.Body.Should().Be("<p>alt</p>", "eine abgelehnte Änderung lässt den Textblock unberührt");
        mailText.Revision.Should().Be(0);
    }

    [Fact]
    public void Change_aendert_fuegt_hinzu_und_loescht_Textbloecke()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Erster")), Sample.Block(2, Sample.German("Zweiter")));
        var first = mailText.ActiveBlocks[0];
        var second = mailText.ActiveBlocks[1];

        mailText.Change(
            new MailTextSettings(Sample.OtherDepartment, 5, "Neu"),
            [new MailTextBlockData(first.Id, 3, [Sample.German("Erster geändert", "Text")]), Sample.Block(1, Sample.German("Dritter"))],
            Now,
            "anna");

        mailText.Name.Should().Be("Neu");
        mailText.DepartmentId.Should().Be(Sample.OtherDepartment);
        mailText.SortOrder.Should().Be(5);
        mailText.Revision.Should().Be(1);

        mailText.ActiveBlocks.Select(block => block.Title).Should().Equal("Dritter", "Erster geändert");
        first.SortOrder.Should().Be(3);
        first.Body.Should().Be("<p>Text</p>");

        second.IsDeleted.Should().BeTrue();
        second.DeletedAt.Should().Be(Now);
        second.DeletedBy.Should().Be("anna");
        mailText.Blocks.Should().HaveCount(3, "der gelöschte Textblock bleibt als Zeile erhalten");
    }

    [Fact]
    public void Change_ersetzt_Texte_als_Ganzes()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Titel", "Text"), Sample.French("Titre", "Texte")));
        var block = mailText.ActiveBlocks.Single();

        mailText.Change(new MailTextSettings(Sample.Department, 1, "Offerte Umzug"), [new MailTextBlockData(block.Id, 1, [Sample.German("Titel", "Text")])], Now, "anna");

        block.TitleFr.Should().BeEmpty();
        block.BodyFr.Should().BeEmpty();
    }

    [Fact]
    public void Change_mit_unbekanntem_oder_geloeschtem_Textblock_laesst_alles_unveraendert()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Erster")), Sample.Block(2, Sample.German("Zweiter")));
        var first = mailText.ActiveBlocks[0];
        var second = mailText.ActiveBlocks[1];
        mailText.RemoveBlock(second.Id, Now, "anna");
        var revision = mailText.Revision;

        var unknown = () => mailText.Change(
            new MailTextSettings(null, 9, "Anders"),
            [new MailTextBlockData(first.Id, 1, [Sample.German("Geändert")]), new MailTextBlockData(MailTextBlockId.New(), 2, [Sample.German("Fremd")])],
            Now,
            "anna");
        var deleted = () => mailText.Change(
            new MailTextSettings(null, 9, "Anders"),
            [new MailTextBlockData(second.Id, 2, [Sample.German("Wieder da")])],
            Now,
            "anna");

        unknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.block_unknown");
        deleted.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.block_unknown");
        mailText.Name.Should().Be("Offerte Umzug");
        mailText.SortOrder.Should().Be(1);
        first.Title.Should().Be("Erster");
        mailText.Revision.Should().Be(revision);
    }

    [Fact]
    public void Change_lehnt_denselben_Textblock_zweimal_ab()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Erster")));
        var first = mailText.ActiveBlocks.Single();

        var act = () => mailText.Change(
            new MailTextSettings(null, 1, "x"),
            [new MailTextBlockData(first.Id, 1, [Sample.German("a")]), new MailTextBlockData(first.Id, 2, [Sample.German("b")])],
            Now,
            "anna");

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.block_duplicate");
        first.Title.Should().Be("Erster");
    }

    [Fact]
    public void Change_mit_ungueltigem_Text_laesst_alles_unveraendert()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Erster")));
        var first = mailText.ActiveBlocks.Single();

        var act = () => mailText.Change(
            new MailTextSettings(null, 9, "Anders"),
            [new MailTextBlockData(first.Id, 1, [Sample.German(new string('t', MailTextBlock.TitleMaxLength + 1))])],
            Now,
            "anna");

        act.Should().Throw<BusinessRuleViolationException>();
        mailText.Name.Should().Be("Offerte Umzug");
        first.Title.Should().Be("Erster");
        mailText.Revision.Should().Be(0);
    }

    [Fact]
    public void RemoveBlock_loescht_logisch_und_erhoeht_die_Revision()
    {
        var mailText = NewMailText(Sample.Block(1, Sample.German("Erster")));
        var first = mailText.ActiveBlocks.Single();

        mailText.RemoveBlock(first.Id, Now, "anna");

        mailText.ActiveBlocks.Should().BeEmpty();
        mailText.Blocks.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
        mailText.Revision.Should().Be(1);

        var again = () => mailText.RemoveBlock(first.Id, Now, "anna");
        again.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.mailtext.block_unknown");
    }

    [Theory]
    [InlineData(null, true, MailTextUsage.General)]
    [InlineData(0, true, MailTextUsage.General)]
    [InlineData(10, true, MailTextUsage.QuotationFollowUp)]
    [InlineData(35, false, MailTextUsage.General)]
    public void Verwendung_des_Altsystems_wird_zugeordnet(int? contextType, bool known, MailTextUsage expected)
    {
        MailTextUsageCodes.TryFromLegacy(contextType, out var usage).Should().Be(known);
        usage.Should().Be(expected);
    }

    [Fact]
    public void Verwendung_hat_feste_Schreibweise_in_der_API()
    {
        MailTextUsage.General.ToCode().Should().Be("general");
        MailTextUsage.QuotationFollowUp.ToCode().Should().Be("quotationFollowUp");
        MailTextUsageCodes.TryParse("quotationFollowUp", out var usage).Should().BeTrue();
        usage.Should().Be(MailTextUsage.QuotationFollowUp);
        MailTextUsageCodes.TryParse("QuotationFollowUp", out _).Should().BeFalse();
        MailTextUsageCodes.TryParse(null, out _).Should().BeFalse();
    }
}
