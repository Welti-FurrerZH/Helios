using FluentAssertions;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Tests.TextBlocks;

public sealed class TextBlockGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static TextBlockGroup NewGroup(Guid? departmentId = null) =>
        TextBlockGroup.Create(TextBlockGroupId.New(), departmentId, 10, new TextBlockTranslations("Offerte", "Offre"));

    private static TextBlockTranslations Titles(string de) => new(de);

    private static TextBlockTranslations Texts(string de) => new(de);

    /// <summary>Ein Absatz des formatierten Textes, wie die Prüfung ihn aus einer Zeile reinen Textes macht.</summary>
    private static string P(string text) => $"<p>{text}</p>";

    // ---- Gruppe ----------------------------------------------------------

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_entfernt_Leerraum_am_Rand()
    {
        var departmentId = Guid.NewGuid();

        var group = TextBlockGroup.Create(
            TextBlockGroupId.New(),
            departmentId,
            20,
            new TextBlockTranslations("  Offerte ", " Offre", null, "Quotation  "),
            legacyId: 7);

        group.DepartmentId.Should().Be(departmentId);
        group.SortOrder.Should().Be(20);
        group.Name.Should().Be("Offerte");
        group.NameFr.Should().Be("Offre");
        group.NameIt.Should().BeEmpty();
        group.NameEn.Should().Be("Quotation");
        group.LegacyId.Should().Be(7);
        group.Blocks.Should().BeEmpty();
    }

    [Fact]
    public void Create_ohne_Id_wird_abgelehnt()
    {
        var act = () => TextBlockGroup.Create(TextBlockGroupId.Empty, null, 0, new TextBlockTranslations("Offerte"));

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_ohne_deutschen_Namen_wird_abgelehnt(string? name)
    {
        var act = () => TextBlockGroup.Create(TextBlockGroupId.New(), null, 0, new TextBlockTranslations(name, "Offre"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.GroupNameRequiredRule);
    }

    [Fact]
    public void Create_mit_zu_langem_Namen_in_einer_Uebersetzung_wird_abgelehnt()
    {
        var tooLong = new string('x', TextBlockGroup.NameMaxLength + 1);

        var act = () => TextBlockGroup.Create(TextBlockGroupId.New(), null, 0, new TextBlockTranslations("Offerte", null, tooLong));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.GroupNameTooLongRule);
    }

    [Fact]
    public void Create_mit_leerer_Bereichs_Id_wird_abgelehnt()
    {
        var act = () => TextBlockGroup.Create(TextBlockGroupId.New(), Guid.Empty, 0, new TextBlockTranslations("Offerte"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.DepartmentInvalidRule);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(TextBlockGroup.SortOrderMax + 1)]
    public void Create_mit_Sortierung_ausserhalb_des_Bereichs_wird_abgelehnt(int sortOrder)
    {
        var act = () => TextBlockGroup.Create(TextBlockGroupId.New(), null, sortOrder, new TextBlockTranslations("Offerte"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.SortOrderInvalidRule);
    }

    [Fact]
    public void Change_ersetzt_Bereich_Sortierung_und_Namen()
    {
        var group = NewGroup(Guid.NewGuid());

        group.Change(null, 30, new TextBlockTranslations("Auftrag"));

        group.DepartmentId.Should().BeNull();
        group.SortOrder.Should().Be(30);
        group.Name.Should().Be("Auftrag");
        // Eine Sprache, die nicht mitgegeben wird, hat danach keinen eigenen Text mehr.
        group.NameFr.Should().BeEmpty();
    }

    [Fact]
    public void Eine_abgelehnte_Aenderung_laesst_die_Gruppe_unberuehrt()
    {
        var group = NewGroup();

        var act = () => group.Change(null, 99, new TextBlockTranslations(" "));

        act.Should().Throw<BusinessRuleViolationException>();
        group.SortOrder.Should().Be(10);
        group.Name.Should().Be("Offerte");
        group.NameFr.Should().Be("Offre");
    }

    // ---- Textblöcke ------------------------------------------------------

    [Fact]
    public void AddBlock_uebernimmt_Titel_und_Text_je_Sprache()
    {
        var group = NewGroup();

        var block = group.AddBlock(
            TextBlockId.New(),
            5,
            new TextBlockTranslations(" Zahlung ", "Paiement"),
            new TextBlockTranslations("Zahlbar innert 30 Tagen.", "Payable dans les 30 jours."),
            legacyId: 42);

        group.Blocks.Should().ContainSingle().Which.Should().BeSameAs(block);
        block.SortOrder.Should().Be(5);
        block.Title.Should().Be("Zahlung");
        block.TitleFr.Should().Be("Paiement");
        block.TitleIt.Should().BeEmpty();
        // Reiner Text als Eingabe wird zu einem Absatz des formatierten Textes.
        block.Text.Should().Be("<p>Zahlbar innert 30 Tagen.</p>");
        block.TextFr.Should().Be("<p>Payable dans les 30 jours.</p>");
        block.TextEn.Should().BeEmpty();
        block.LegacyId.Should().Be(42);
        block.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void AddBlock_behaelt_die_erlaubte_Formatierung()
    {
        var group = NewGroup();
        const string formatted =
            "<p>Zahlbar <strong>innert 30 Tagen</strong>, <em>netto</em> und <u>ohne Abzug</u>.</p>" +
            "<ul><li>Bar</li><li>Rechnung</li></ul>" +
            "<ol><li>Anzahlung</li><li>Restzahlung</li></ol>";

        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), new TextBlockTranslations(formatted, P("Paiement") + P("net")));

        block.Text.Should().Be(formatted);
        block.TextFr.Should().Be("<p>Paiement</p><p>net</p>");
    }

    [Fact]
    public void AddBlock_prueft_den_Text_und_entfernt_Skripte_und_Attribute()
    {
        var group = NewGroup();

        var block = group.AddBlock(
            TextBlockId.New(),
            0,
            Titles("Zahlung"),
            new TextBlockTranslations(
                "<p onclick=\"stehlen()\" style=\"color:red\">Hallo <script>alert(1)</script>Welt</p>",
                "<p><b>gras</b> et <i>italique</i></p>"));

        block.Text.Should().Be("<p>Hallo Welt</p>");
        block.Text.Should().NotContain("script").And.NotContain("onclick").And.NotContain("style");
        // Gleichbedeutende Elemente werden auf den erlaubten Vorrat zurückgeführt.
        block.TextFr.Should().Be("<p><strong>gras</strong> et <em>italique</em></p>");
    }

    [Fact]
    public void Der_Titel_bleibt_reiner_Text_und_wird_nicht_als_Markup_gelesen()
    {
        var group = NewGroup();

        var block = group.AddBlock(TextBlockId.New(), 0, Titles(" <b>Zahlung</b> "), Texts("Text"));

        block.Title.Should().Be("<b>Zahlung</b>");
    }

    [Fact]
    public void AddBlock_laesst_einen_leeren_Text_zu()
    {
        var group = NewGroup();

        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Platzhalter"), TextBlockTranslations.None);

        block.Text.Should().BeEmpty();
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
        var group = NewGroup();

        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Platzhalter"), Texts(text));

        block.Text.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  ", "")]
    [InlineData("Zahlbar sofort.", "<p>Zahlbar sofort.</p>")]
    [InlineData("<p>Zahlbar <strong>sofort</strong>.</p>", "<p>Zahlbar <strong>sofort</strong>.</p>")]
    public void NormalizeText_liefert_die_gespeicherte_Form(string? text, string expected)
    {
        var normalized = TextBlock.NormalizeText(text);

        normalized.Should().Be(expected);
        // Die Prüfung ändert geprüften Text nicht mehr.
        TextBlock.NormalizeText(normalized).Should().Be(normalized);
    }

    [Fact]
    public void AddBlock_ohne_deutschen_Titel_wird_abgelehnt()
    {
        var group = NewGroup();

        var act = () => group.AddBlock(TextBlockId.New(), 0, new TextBlockTranslations("", "Paiement"), Texts("Text"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.BlockTitleRequiredRule);
        group.Blocks.Should().BeEmpty();
    }

    [Fact]
    public void AddBlock_mit_zu_langem_Titel_wird_abgelehnt()
    {
        var group = NewGroup();

        var act = () => group.AddBlock(TextBlockId.New(), 0, Titles(new string('x', TextBlock.TitleMaxLength + 1)), Texts("Text"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.BlockTitleTooLongRule);
    }

    [Fact]
    public void AddBlock_mit_zu_langem_Text_wird_abgelehnt()
    {
        var group = NewGroup();
        var tooLong = new string('x', TextBlock.TextMaxLength + 1);

        var act = () => group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), new TextBlockTranslations("Text", null, null, tooLong));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.BlockTextTooLongRule);
    }

    [Fact]
    public void Die_Hoechstlaenge_des_Textes_gilt_fuer_die_gespeicherte_Zeichenkette()
    {
        var group = NewGroup();

        // Ein Absatz kostet sieben Zeichen: <p> und </p>.
        var longest = new string('x', TextBlock.TextMaxLength - P(string.Empty).Length);
        var fits = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts(longest));
        var act = () => group.AddBlock(TextBlockId.New(), 1, Titles("Zahlung"), Texts(longest + "x"));

        fits.Text.Should().HaveLength(TextBlock.TextMaxLength);
        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.BlockTextTooLongRule);
    }

    [Fact]
    public void AddBlock_mit_negativer_Sortierung_wird_abgelehnt()
    {
        var group = NewGroup();

        var act = () => group.AddBlock(TextBlockId.New(), -1, Titles("Zahlung"), Texts("Text"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.SortOrderInvalidRule);
    }

    [Fact]
    public void AddBlock_mit_einer_bereits_vorhandenen_Id_wird_abgelehnt()
    {
        var group = NewGroup();
        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts("Text"));

        var act = () => group.AddBlock(block.Id, 0, Titles("Versicherung"), Texts("Text"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.BlockDuplicateRule);
    }

    [Fact]
    public void Zwei_Textbloecke_duerfen_denselben_Titel_tragen()
    {
        // Das Altsystem kennt keine Eindeutigkeit der Titel; das bleibt so.
        var group = NewGroup();
        group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts("Variante A"));

        group.AddBlock(TextBlockId.New(), 1, Titles("Zahlung"), Texts("Variante B"));

        group.Blocks.Should().HaveCount(2);
    }

    [Fact]
    public void ChangeBlock_ersetzt_Sortierung_Titel_und_Text()
    {
        var group = NewGroup();
        var block = group.AddBlock(TextBlockId.New(), 0, new TextBlockTranslations("Zahlung", "Paiement"), Texts("Alt"));

        group.ChangeBlock(block.Id, 3, Titles("Zahlungsbedingungen"), new TextBlockTranslations("Neu", null, "Nuovo"));

        block.SortOrder.Should().Be(3);
        block.Title.Should().Be("Zahlungsbedingungen");
        block.TitleFr.Should().BeEmpty();
        block.Text.Should().Be(P("Neu"));
        block.TextIt.Should().Be(P("Nuovo"));
    }

    [Fact]
    public void Eine_abgelehnte_Aenderung_laesst_den_Textblock_unberuehrt()
    {
        var group = NewGroup();
        var block = group.AddBlock(TextBlockId.New(), 2, Titles("Zahlung"), Texts("Alt"));

        var act = () => group.ChangeBlock(block.Id, 7, Titles(""), Texts("Neu"));

        act.Should().Throw<BusinessRuleViolationException>();
        block.SortOrder.Should().Be(2);
        block.Title.Should().Be("Zahlung");
        block.Text.Should().Be(P("Alt"));
    }

    [Fact]
    public void ReplaceBlockTexts_ersetzt_nur_den_Text()
    {
        var group = NewGroup();
        var block = group.AddBlock(TextBlockId.New(), 4, new TextBlockTranslations("Zahlung", "Paiement"), new TextBlockTranslations("Alt", "Ancien"));

        group.ReplaceBlockTexts(block.Id, new TextBlockTranslations("<p><strong>Neu</strong></p>"));

        block.Text.Should().Be("<p><strong>Neu</strong></p>");
        // Eine Sprache, die nicht mitgegeben wird, hat danach keinen eigenen Text mehr.
        block.TextFr.Should().BeEmpty();
        block.SortOrder.Should().Be(4);
        block.Title.Should().Be("Zahlung");
        block.TitleFr.Should().Be("Paiement");
    }

    [Fact]
    public void ReplaceBlockTexts_gilt_auch_fuer_einen_geloeschten_Textblock()
    {
        var group = NewGroup();
        var block = group.AddRemovedBlock(TextBlockId.New(), 0, Titles("Alt"), Texts("Text"), 9, Now, "altsystem:3");

        group.ReplaceBlockTexts(block.Id, Texts("<p><em>Text</em></p>"));

        block.Text.Should().Be("<p><em>Text</em></p>");
        block.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void ReplaceBlockTexts_prueft_den_Text_und_laesst_bei_einer_Ablehnung_alles_unberuehrt()
    {
        var group = NewGroup();
        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), new TextBlockTranslations("Alt", "Ancien"));

        var tooLong = () => group.ReplaceBlockTexts(
            block.Id, new TextBlockTranslations("Neu", new string('x', TextBlock.TextMaxLength + 1)));
        var unknown = () => group.ReplaceBlockTexts(TextBlockId.New(), Texts("Neu"));

        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TextBlockGroup.BlockTextTooLongRule);
        unknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TextBlockGroup.BlockNotFoundRule);
        block.Text.Should().Be(P("Alt"));
        block.TextFr.Should().Be(P("Ancien"));

        group.ReplaceBlockTexts(block.Id, Texts("<p>Neu<script>alert(1)</script></p>"));
        block.Text.Should().Be(P("Neu"));
    }

    [Fact]
    public void ChangeBlock_fuer_einen_unbekannten_Textblock_wird_abgelehnt()
    {
        var group = NewGroup();

        var act = () => group.ChangeBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts("Text"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(TextBlockGroup.BlockNotFoundRule);
    }

    [Fact]
    public void RemoveBlock_loescht_logisch_und_der_Textblock_bleibt_als_Historie()
    {
        var group = NewGroup();
        var keep = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts("Text"));
        var remove = group.AddBlock(TextBlockId.New(), 1, Titles("Versicherung"), Texts("Text"));

        group.RemoveBlock(remove.Id, Now, "anna");

        remove.IsDeleted.Should().BeTrue();
        remove.DeletedAt.Should().Be(Now);
        remove.DeletedBy.Should().Be("anna");
        group.Blocks.Should().HaveCount(2);
        group.ActiveBlocks.Should().ContainSingle().Which.Should().BeSameAs(keep);
    }

    [Fact]
    public void Ein_geloeschter_Textblock_laesst_sich_weder_aendern_noch_noch_einmal_loeschen()
    {
        var group = NewGroup();
        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts("Text"));
        group.RemoveBlock(block.Id, Now, "anna");

        var change = () => group.ChangeBlock(block.Id, 0, Titles("Zahlung"), Texts("Neu"));
        var remove = () => group.RemoveBlock(block.Id, Now, "anna");

        change.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TextBlockGroup.BlockNotFoundRule);
        remove.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TextBlockGroup.BlockNotFoundRule);
    }

    [Fact]
    public void AddRemovedBlock_fuegt_einen_bereits_geloeschten_Textblock_hinzu()
    {
        var group = NewGroup();

        var block = group.AddRemovedBlock(TextBlockId.New(), 0, Titles("Alt"), Texts("Text"), 9, Now, "altsystem:3");

        block.IsDeleted.Should().BeTrue();
        block.LegacyId.Should().Be(9);
        group.Blocks.Should().ContainSingle();
        group.ActiveBlocks.Should().BeEmpty();
    }

    [Fact]
    public void Ein_neuer_Textblock_erhaelt_den_Mandanten_seiner_Gruppe()
    {
        var tenantId = Guid.NewGuid();
        var group = NewGroup();
        group.SetTenant(tenantId);

        var block = group.AddBlock(TextBlockId.New(), 0, Titles("Zahlung"), Texts("Text"));

        block.TenantId.Should().Be(tenantId);
    }

    // ---- Texte je Sprache ------------------------------------------------

    [Fact]
    public void TextIn_liefert_die_Sprache_und_ersatzweise_Deutsch()
    {
        var texts = new TextBlockTranslations("Zahlung", "Paiement");

        texts.TextIn(LanguageCode.De).Should().Be("Zahlung");
        texts.TextIn(LanguageCode.Fr).Should().Be("Paiement");
        texts.TextIn(LanguageCode.It).Should().Be("Zahlung");
        texts.OwnTextIn(LanguageCode.It).Should().BeEmpty();
        texts.OwnTextIn(LanguageCode.En).Should().BeEmpty();
    }

    [Fact]
    public void RichTextIn_liefert_die_Sprache_und_bei_leerem_formatiertem_Text_Deutsch()
    {
        // Italienisch und Englisch haben Elemente, aber kein sichtbares Zeichen.
        var texts = new TextBlockTranslations("<p>Zahlbar sofort.</p>", "<p>Payable de suite.</p>", "<p></p>", "<p><br></p>");

        texts.RichTextIn(LanguageCode.De).Should().Be("<p>Zahlbar sofort.</p>");
        texts.RichTextIn(LanguageCode.Fr).Should().Be("<p>Payable de suite.</p>");
        texts.RichTextIn(LanguageCode.It).Should().Be("<p>Zahlbar sofort.</p>");
        texts.RichTextIn(LanguageCode.En).Should().Be("<p>Zahlbar sofort.</p>");
        new TextBlockTranslations("<p>Zahlbar sofort.</p>").RichTextIn(LanguageCode.Fr).Should().Be("<p>Zahlbar sofort.</p>");
        TextBlockTranslations.None.RichTextIn(LanguageCode.Fr).Should().BeEmpty();
    }

    [Fact]
    public void None_ist_in_jeder_Sprache_leer()
    {
        var none = TextBlockTranslations.None;

        none.De.Should().BeEmpty();
        none.Fr.Should().BeEmpty();
        none.It.Should().BeEmpty();
        none.En.Should().BeEmpty();
    }

    [Fact]
    public void GetNames_GetTitles_und_GetTexts_liefern_alle_Sprachen()
    {
        var group = NewGroup();
        var block = group.AddBlock(
            TextBlockId.New(),
            0,
            new TextBlockTranslations("Zahlung", "Paiement", "Pagamento", "Payment"),
            new TextBlockTranslations("de", "fr", "it", "en"));

        group.GetNames().Should().Be(new TextBlockTranslations("Offerte", "Offre", string.Empty, string.Empty));
        block.GetTitles().Should().Be(new TextBlockTranslations("Zahlung", "Paiement", "Pagamento", "Payment"));
        block.GetTexts().Should().Be(new TextBlockTranslations(P("de"), P("fr"), P("it"), P("en")));
    }
}
