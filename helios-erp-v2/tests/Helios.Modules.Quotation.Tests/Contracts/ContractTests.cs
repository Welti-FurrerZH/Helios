using FluentAssertions;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Tests.Contracts;

public sealed class ContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    private static Contract NewContract(string name = "AGB Umzug", int sortOrder = 1) =>
        Contract.Create(ContractId.New(), sortOrder, name, null);

    private static ContractBlockText[] German(string title, string text = "") =>
        [new ContractBlockText(LanguageCode.De, title, text)];

    // ---- Vertrag ---------------------------------------------------------

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_schneidet_Leerraum_ab()
    {
        var department = Guid.NewGuid();

        var contract = Contract.Create(ContractId.New(), 3, "  AGB Umzug  ", department, legacyId: 7);

        contract.SortOrder.Should().Be(3);
        contract.Name.Should().Be("AGB Umzug");
        contract.DepartmentId.Should().Be(department);
        contract.LegacyId.Should().Be(7);
        contract.Revision.Should().Be(0);
        contract.Blocks.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_eine_leere_Id_ab()
    {
        var act = () => Contract.Create(ContractId.Empty, 1, "AGB", null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_einen_leeren_Namen_fuer_Altdaten()
    {
        var contract = Contract.Create(ContractId.New(), 0, null, null);

        contract.Name.Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Contract.SortOrderMax + 1)]
    public void Create_lehnt_eine_Sortierung_ausserhalb_des_Bereichs_ab(int sortOrder)
    {
        var act = () => Contract.Create(ContractId.New(), sortOrder, "AGB", null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.sort_order_out_of_range");
    }

    [Fact]
    public void Create_lehnt_einen_zu_langen_Namen_ab()
    {
        var act = () => Contract.Create(ContractId.New(), 1, new string('a', Contract.NameMaxLength + 1), null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.name_too_long");
    }

    [Fact]
    public void Create_lehnt_einen_leeren_Bereich_ab()
    {
        var act = () => Contract.Create(ContractId.New(), 1, "AGB", Guid.Empty);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.department_empty");
    }

    [Fact]
    public void Change_aendert_die_Angaben_und_zaehlt_die_Revision()
    {
        var contract = NewContract();
        var department = Guid.NewGuid();

        contract.Change(5, "AGB Lager", department);

        contract.SortOrder.Should().Be(5);
        contract.Name.Should().Be("AGB Lager");
        contract.DepartmentId.Should().Be(department);
        contract.Revision.Should().Be(1);
    }

    [Fact]
    public void Change_laesst_den_Vertrag_bei_einer_abgelehnten_Eingabe_unberuehrt()
    {
        var contract = NewContract("AGB Umzug", 2);

        var act = () => contract.Change(9, new string('a', Contract.NameMaxLength + 1), null);

        act.Should().Throw<BusinessRuleViolationException>();
        contract.SortOrder.Should().Be(2);
        contract.Name.Should().Be("AGB Umzug");
        contract.Revision.Should().Be(0);
    }

    // ---- Textblöcke ------------------------------------------------------

    [Fact]
    public void AddBlock_uebernimmt_die_Texte_je_Sprache()
    {
        var contract = NewContract();

        var block = contract.AddBlock(
            ContractBlockId.New(),
            1,
            [
                new ContractBlockText(LanguageCode.De, " Haftung ", "<p>Zeile 1</p><p>Zeile 2</p>"),
                new ContractBlockText(LanguageCode.Fr, "Responsabilité", "Ligne 1"),
            ],
            legacyId: 11);

        block.Title.Should().Be("Haftung");
        block.Text.Should().Be("<p>Zeile 1</p><p>Zeile 2</p>");
        block.TitleFr.Should().Be("Responsabilité");
        block.TextFr.Should().Be("<p>Ligne 1</p>", "reiner Text als Eingabe wird zu einem Absatz");
        block.TitleIt.Should().BeEmpty();
        block.TextEn.Should().BeEmpty();
        block.LegacyId.Should().Be(11);
        contract.Revision.Should().Be(1);
        contract.ActiveBlocks.Should().ContainSingle();
    }

    // ---- Vertragstext: formatierter Text -----------------------------------

    [Fact]
    public void Vertragstext_behaelt_die_erlaubte_Formatierung()
    {
        const string Formatted =
            "<p><strong>Haftung</strong> und <em>Gewähr</em>, <u>wichtig</u></p>"
            + "<ul><li>Erstens</li><li>Zweitens</li></ul>"
            + "<ol><li>Eins</li></ol>";

        var block = NewContract().AddBlock(ContractBlockId.New(), 1, German("Haftung", Formatted));

        block.Text.Should().Be(Formatted);
        RichText.ToPlainText(block.Text).Should().Contain("Haftung und Gewähr, wichtig");
    }

    [Fact]
    public void Vertragstext_wird_geprueft_Skript_und_Attribute_entfallen()
    {
        var block = NewContract().AddBlock(
            ContractBlockId.New(),
            1,
            German("Haftung", "<p onclick=\"x()\" style=\"color:red\">Text <b>fett</b></p><script>alert('x')</script>"));

        block.Text.Should().Be("<p>Text <strong>fett</strong></p>");
        block.Text.Should().NotContain("script").And.NotContain("alert").And.NotContain("onclick").And.NotContain("style");
    }

    [Fact]
    public void Titel_bleibt_reiner_Text_und_wird_nicht_geprueft()
    {
        var block = NewContract().AddBlock(ContractBlockId.New(), 1, German("Haftung <b>A & B</b>", "Text"));

        block.Title.Should().Be("Haftung <b>A & B</b>", "der Titel ist reiner Text; die Oberfläche gibt ihn als Text aus");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<p></p>")]
    [InlineData("<p>  </p><p><br></p>")]
    public void Vertragstext_ohne_sichtbares_Zeichen_wird_leer(string text)
    {
        var block = NewContract().AddBlock(ContractBlockId.New(), 1, German("Haftung", text));

        block.Text.Should().BeEmpty();
    }

    [Fact]
    public void Die_Hoechstlaenge_gilt_fuer_die_gespeicherte_Zeichenkette()
    {
        // Die Elemente des Absatzes zählen mit: «<p>» und «</p>» sind sieben Zeichen.
        const int Markup = 7;
        var contract = NewContract();

        var fits = contract.AddBlock(
            ContractBlockId.New(), 1, German("Haftung", new string('a', ContractBlock.TextMaxLength - Markup)));
        var tooLong = () => contract.AddBlock(
            ContractBlockId.New(), 2, German("Zahlung", new string('a', ContractBlock.TextMaxLength - Markup + 1)));

        fits.Text.Length.Should().Be(ContractBlock.TextMaxLength);
        tooLong.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_text_too_long");
        contract.ActiveBlocks.Should().ContainSingle();
    }

    [Fact]
    public void NormalizeText_ist_die_gespeicherte_Form_und_aendert_sie_nicht_noch_einmal()
    {
        var stored = ContractBlock.NormalizeText("<div>Erster</div><p>Zweiter <i>kursiv</i></p>");

        stored.Should().Be("<p>Erster</p><p>Zweiter <em>kursiv</em></p>");
        ContractBlock.NormalizeText(stored).Should().Be(stored);
        ContractBlock.NormalizeText(null).Should().BeEmpty();
    }

    // ---- Vertragstexte ersetzen (Datenübernahme) ---------------------------

    [Fact]
    public void ReplaceBlockTexts_ersetzt_nur_die_genannten_Vertragstexte()
    {
        var contract = NewContract();
        var block = contract.AddBlock(
            ContractBlockId.New(),
            3,
            [new ContractBlockText(LanguageCode.De, "Haftung", "alt"), new ContractBlockText(LanguageCode.It, "Responsabilità", "vecchio")]);
        var revision = contract.Revision;

        var changed = contract.ReplaceBlockTexts(
            block.Id,
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p><strong>neu</strong></p>" });

        changed.Should().BeTrue();
        block.Text.Should().Be("<p><strong>neu</strong></p>");
        block.Title.Should().Be("Haftung");
        block.SortOrder.Should().Be(3);
        block.TitleIt.Should().Be("Responsabilità");
        block.TextIt.Should().Be("<p>vecchio</p>", "eine nicht genannte Sprache behält ihren Text");
        contract.Revision.Should().Be(revision + 1);
    }

    [Fact]
    public void ReplaceBlockTexts_ohne_Unterschied_laesst_den_Vertrag_unberuehrt()
    {
        var contract = NewContract();
        var block = contract.AddBlock(ContractBlockId.New(), 1, German("Haftung", "<p><em>gleich</em></p>"));
        var revision = contract.Revision;

        var changed = contract.ReplaceBlockTexts(
            block.Id,
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p><i>gleich</i></p>", [LanguageCode.Fr] = "<p> </p>" });

        changed.Should().BeFalse("der geprüfte Text entspricht dem gespeicherten");
        contract.Revision.Should().Be(revision);
    }

    [Fact]
    public void ReplaceBlockTexts_erreicht_auch_geloeschte_Textbloecke()
    {
        var contract = NewContract();
        var block = contract.AddBlock(ContractBlockId.New(), 1, German("Haftung", "alt"));
        contract.RemoveBlock(block.Id, Now, "anna");

        var changed = contract.ReplaceBlockTexts(
            block.Id,
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p><u>neu</u></p>" });

        changed.Should().BeTrue();
        block.Text.Should().Be("<p><u>neu</u></p>");
        block.IsDeleted.Should().BeTrue("das Ersetzen der Texte stellt den Textblock nicht wieder her");
    }

    [Fact]
    public void ReplaceBlockTexts_prueft_Laenge_und_Zugehoerigkeit_und_aendert_dann_nichts()
    {
        var contract = NewContract();
        var block = contract.AddBlock(ContractBlockId.New(), 1, German("Haftung", "alt"));
        var revision = contract.Revision;

        var tooLong = () => contract.ReplaceBlockTexts(
            block.Id,
            new Dictionary<LanguageCode, string>
            {
                [LanguageCode.De] = "<p>neu</p>",
                [LanguageCode.En] = new string('a', ContractBlock.TextMaxLength + 1),
            });
        var foreign = () => contract.ReplaceBlockTexts(
            ContractBlockId.New(),
            new Dictionary<LanguageCode, string> { [LanguageCode.De] = "<p>neu</p>" });

        tooLong.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_text_too_long");
        foreign.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_not_found");
        block.Text.Should().Be("<p>alt</p>", "eine abgelehnte Änderung lässt den Textblock unberührt");
        contract.Revision.Should().Be(revision);
    }

    [Fact]
    public void AddBlock_lehnt_dieselbe_Sprache_zweimal_ab()
    {
        var contract = NewContract();

        var act = () => contract.AddBlock(
            ContractBlockId.New(),
            1,
            [new ContractBlockText(LanguageCode.De, "A", ""), new ContractBlockText(LanguageCode.De, "B", "")]);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_language_duplicate");
        contract.Blocks.Should().BeEmpty();
    }

    [Fact]
    public void AddBlock_lehnt_zu_lange_Texte_ab()
    {
        var contract = NewContract();

        var title = () => contract.AddBlock(ContractBlockId.New(), 1, German(new string('a', ContractBlock.TitleMaxLength + 1)));
        var text = () => contract.AddBlock(ContractBlockId.New(), 1, German("Haftung", new string('a', ContractBlock.TextMaxLength + 1)));

        title.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_title_too_long");
        text.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_text_too_long");
    }

    [Fact]
    public void AddBlock_lehnt_dieselbe_Id_zweimal_ab()
    {
        var contract = NewContract();
        var id = ContractBlockId.New();
        contract.AddBlock(id, 1, German("Haftung"));

        var act = () => contract.AddBlock(id, 2, German("Zahlung"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.contract.block_duplicate");
    }

    [Fact]
    public void ChangeBlock_ersetzt_die_Texte_als_Ganzes()
    {
        var contract = NewContract();
        var block = contract.AddBlock(
            ContractBlockId.New(),
            1,
            [new ContractBlockText(LanguageCode.De, "Haftung", "alt"), new ContractBlockText(LanguageCode.It, "Responsabilità", "vecchio")]);

        contract.ChangeBlock(block.Id, 4, German("Haftung neu", "neu"));

        block.SortOrder.Should().Be(4);
        block.Title.Should().Be("Haftung neu");
        block.Text.Should().Be("<p>neu</p>");
        block.TitleIt.Should().BeEmpty("eine nicht mitgegebene Sprache verliert ihre Texte");
        block.TextIt.Should().BeEmpty();
        contract.Revision.Should().Be(2);
    }

    [Fact]
    public void RemoveBlock_markiert_den_Textblock_als_geloescht()
    {
        var contract = NewContract();
        var block = contract.AddBlock(ContractBlockId.New(), 1, German("Haftung"));

        contract.RemoveBlock(block.Id, Now, "anna");

        block.IsDeleted.Should().BeTrue();
        block.DeletedAt.Should().Be(Now);
        block.DeletedBy.Should().Be("anna");
        contract.ActiveBlocks.Should().BeEmpty();
        contract.Blocks.Should().ContainSingle("der Textblock bleibt als Historie erhalten");
    }

    [Fact]
    public void Ein_geloeschter_Textblock_laesst_sich_weder_aendern_noch_erneut_loeschen()
    {
        var contract = NewContract();
        var block = contract.AddBlock(ContractBlockId.New(), 1, German("Haftung"));
        contract.RemoveBlock(block.Id, Now, "anna");

        var change = () => contract.ChangeBlock(block.Id, 1, German("Neu"));
        var remove = () => contract.RemoveBlock(block.Id, Now, "anna");

        change.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.contract.block_not_found");
        remove.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.contract.block_not_found");
    }

    [Fact]
    public void RemoveAllBlocks_loescht_alle_aktiven_Textbloecke()
    {
        var contract = NewContract();
        contract.AddBlock(ContractBlockId.New(), 1, German("Haftung"));
        contract.AddBlock(ContractBlockId.New(), 2, German("Zahlung"));

        contract.RemoveAllBlocks(Now, "anna");

        contract.ActiveBlocks.Should().BeEmpty();
        contract.Blocks.Should().OnlyContain(block => block.IsDeleted);
    }

    [Fact]
    public void ActiveBlocks_sind_nach_Sortierung_und_Titel_geordnet()
    {
        var contract = NewContract();
        contract.AddBlock(ContractBlockId.New(), 2, German("Zahlung"));
        contract.AddBlock(ContractBlockId.New(), 1, German("Versicherung"));
        contract.AddBlock(ContractBlockId.New(), 1, German("Haftung"));

        contract.ActiveBlocks.Select(block => block.Title).Should().Equal("Haftung", "Versicherung", "Zahlung");
    }

    [Fact]
    public void TextIn_faellt_je_Feld_auf_Deutsch_zurueck()
    {
        var contract = NewContract();
        var block = contract.AddBlock(
            ContractBlockId.New(),
            1,
            [
                new ContractBlockText(LanguageCode.De, "Haftung", "<p>Deutscher <strong>Text</strong></p>"),
                new ContractBlockText(LanguageCode.Fr, "Responsabilité", "<p> </p><p><br></p>"),
                new ContractBlockText(LanguageCode.It, "", "<p>Testo italiano</p>"),
            ]);

        var french = block.TextIn(LanguageCode.Fr);
        var italian = block.TextIn(LanguageCode.It);
        var english = block.TextIn(LanguageCode.En);

        french.Title.Should().Be("Responsabilité");
        french.Text.Should().Be(
            "<p>Deutscher <strong>Text</strong></p>",
            "ein formatierter Text ohne sichtbares Zeichen gilt als fehlend");
        italian.Title.Should().Be("Haftung");
        italian.Text.Should().Be("<p>Testo italiano</p>");
        english.Title.Should().Be("Haftung");
        english.Text.Should().Be("<p>Deutscher <strong>Text</strong></p>");
        block.OwnTextIn(LanguageCode.Fr).Text.Should().BeEmpty();
    }

    [Fact]
    public void GetTexts_liefert_immer_alle_vier_Sprachen()
    {
        var contract = NewContract();
        var block = contract.AddBlock(ContractBlockId.New(), 1, German("Haftung"));

        block.GetTexts().Select(text => text.Language.Value).Should().Equal("de", "fr", "it", "en");
    }
}

public sealed class LegacyContractTextTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  Reiner Text  ", "Reiner Text")]
    [InlineData("Zeile 1\r\nZeile 2  \r\n\r\n", "Zeile 1\nZeile 2")]
    public void Reiner_Text_bleibt_bis_auf_Leerraum_und_Zeilenenden_unveraendert(string? source, string expected)
    {
        LegacyContractText.IsRtf(source).Should().BeFalse();
        LegacyContractText.ToPlainText(source).Should().Be(expected);
    }

    [Fact]
    public void Rtf_wird_zu_reinem_Text_mit_Absaetzen_und_Sonderzeichen()
    {
        const string Rtf = @"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}}\pard\b Titel\b0\par Zeile mit \'fcmlaut und \u8364?\par}";

        LegacyContractText.IsRtf(Rtf).Should().BeTrue();
        LegacyContractText.ToPlainText(Rtf).Should().Be("Titel\nZeile mit ümlaut und €");
    }

    [Fact]
    public void Rtf_ohne_Text_ergibt_einen_leeren_Text()
    {
        const string Rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\colortbl ;\red0\green0\blue0;}\pard\par}";

        LegacyContractText.ToPlainText(Rtf).Should().BeEmpty();
    }

    [Fact]
    public void Rtf_behaelt_Tabulatoren_und_maskierte_Klammern()
    {
        const string Rtf = @"{\rtf1 A\tab B \{c\} \\ d\par}";

        LegacyContractText.ToPlainText(Rtf).Should().Be("A\tB {c} \\ d");
    }

    [Fact]
    public void Markup_in_reinem_Text_wird_nicht_gedeutet()
    {
        LegacyContractText.ToPlainText("<b>fett</b>").Should().Be("<b>fett</b>");
    }
}
