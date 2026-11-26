using FluentAssertions;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Tests.MailTexts;

public sealed class MailTextPlaceholdersTests
{
    private static Dictionary<string, string?> Values(params (string Name, string? Value)[] entries) =>
        entries.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal);

    [Fact]
    public void Known_nennt_die_Platzhalter_des_Altsystems()
    {
        MailTextPlaceholders.Known.Select(placeholder => placeholder.Name).Should().BeEquivalentTo(
            "BriefAnrede", "TelDirekt", "EMail", "Sachbearbeiter", "Zahlungskondition", "Rabatt");
        MailTextPlaceholders.Known.Should().OnlyContain(placeholder => placeholder.Token == "[[" + placeholder.Name + "]]");
        MailTextPlaceholders.Known.Should().OnlyContain(placeholder => placeholder.InQuotationMail || placeholder.InFollowUpMail);
        MailTextPlaceholders.IsKnown("Rabatt").Should().BeTrue();
        MailTextPlaceholders.IsKnown("rabatt").Should().BeFalse("Gross- und Kleinschreibung zählen wie im Altsystem");
        MailTextPlaceholders.IsKnown(null).Should().BeFalse();
    }

    // ---- Titel: reiner Text, er wird zum Betreff ---------------------------

    [Fact]
    public void FindInTitle_liefert_jeden_Namen_einmal_in_der_Reihenfolge_des_Auftretens()
    {
        const string title = "[[BriefAnrede]] Ihr [[Sachbearbeiter]], [[TelDirekt]] – [[Sachbearbeiter]] [[Eigenes_Feld2]] [[ nicht ]] [[]] [x]";

        MailTextPlaceholders.FindInTitle(title).Should().Equal("BriefAnrede", "Sachbearbeiter", "TelDirekt", "Eigenes_Feld2");
        MailTextPlaceholders.FindUnknownInTitle(title).Should().Equal("Eigenes_Feld2");
        MailTextPlaceholders.FindInTitle(null).Should().BeEmpty();
        MailTextPlaceholders.FindInTitle(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void FindInTitle_deutet_den_Titel_nicht_als_formatierten_Text()
    {
        // Der Titel ist reiner Text: Was wie ein Element aussieht, steht wirklich zwischen den Klammern.
        MailTextPlaceholders.FindInTitle("[[Brief<strong>Anrede</strong>]] [[Rabatt]]").Should().Equal("Rabatt");
    }

    [Fact]
    public void FillTitle_ersetzt_alle_Vorkommen_und_maskiert_nichts()
    {
        var result = MailTextPlaceholders.FillTitle(
            "Offerte für [[BriefAnrede]]: [[Rabatt]] % – [[Rabatt]] %",
            Values(("BriefAnrede", "Müller & Söhne <AG>"), ("Rabatt", "5")));

        result.Text.Should().Be("Offerte für Müller & Söhne <AG>: 5 % – 5 %", "der Betreff ist reiner Text und kein HTML");
        result.Unresolved.Should().BeEmpty();
        result.Split.Should().BeEmpty();
    }

    [Fact]
    public void FillTitle_laesst_Platzhalter_ohne_Wert_stehen_und_meldet_sie()
    {
        var result = MailTextPlaceholders.FillTitle(
            "[[BriefAnrede]] [[Zahlungskondition]] [[Unbekannt]] [[Zahlungskondition]]",
            Values(("BriefAnrede", "Guten Tag")));

        result.Text.Should().Be("Guten Tag [[Zahlungskondition]] [[Unbekannt]] [[Zahlungskondition]]");
        result.Unresolved.Should().Equal("Zahlungskondition", "Unbekannt");
    }

    [Fact]
    public void FillTitle_ersetzt_einen_Eintrag_ohne_Wert_durch_nichts()
    {
        var result = MailTextPlaceholders.FillTitle("Tel. [[TelDirekt]].", Values(("TelDirekt", null)));

        result.Text.Should().Be("Tel. .");
        result.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void FillTitle_unterscheidet_Gross_und_Kleinschreibung()
    {
        var caseInsensitive = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["rabatt"] = "5" };

        var result = MailTextPlaceholders.FillTitle("[[Rabatt]] % / [[rabatt]] %", caseInsensitive);

        result.Text.Should().Be("[[Rabatt]] % / 5 %");
        result.Unresolved.Should().Equal("Rabatt");
    }

    [Fact]
    public void FillTitle_ersetzt_eingesetzte_Werte_nicht_noch_einmal()
    {
        var result = MailTextPlaceholders.FillTitle(
            "[[BriefAnrede]] [[Sachbearbeiter]]",
            Values(("BriefAnrede", "[[Sachbearbeiter]]"), ("Sachbearbeiter", "Anna")));

        result.Text.Should().Be("[[Sachbearbeiter]] Anna");
    }

    [Fact]
    public void FillTitle_laesst_Text_ohne_Platzhalter_und_fast_Platzhalter_unveraendert()
    {
        const string title = "Preis [netto] [[ Rabatt ]] [[Rabatt] ]] <b>fett</b> & Co.";

        var result = MailTextPlaceholders.FillTitle(title, Values(("Rabatt", "5")));

        result.Text.Should().Be(title);
        result.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void FillTitle_bleibt_einzeilig_auch_mit_mehrzeiligen_Werten()
    {
        var result = MailTextPlaceholders.FillTitle(
            "Offerte, [[Zahlungskondition]]",
            Values(("Zahlungskondition", "30 Tage\r\nnetto\tzahlbar")));

        result.Text.Should().Be("Offerte, 30 Tage netto zahlbar", "ein Betreff ist eine Zeile");
    }

    [Fact]
    public void FillTitle_mit_leerer_Vorlage_liefert_leeren_Text()
    {
        var fromNull = MailTextPlaceholders.FillTitle(null, Values());

        fromNull.Text.Should().BeEmpty();
        fromNull.Unresolved.Should().BeEmpty();
        fromNull.Split.Should().BeEmpty();
        MailTextPlaceholders.FillTitle(string.Empty, Values()).Text.Should().BeEmpty();
    }

    // ---- Mailtext (Body): formatierter Text --------------------------------

    [Fact]
    public void FindInBody_sucht_im_reinen_Text_des_formatierten_Textes()
    {
        const string body =
            "<p>[[BriefAnrede]]</p>"
            + "<p>Ihr <strong>[[Sachbearbeiter]]</strong>, [[TelDirekt]] – [[Sachbearbeiter]] [[Eigenes_Feld2]] [[ nicht ]] [[]] [x]</p>"
            + "<ul><li>[[Rabatt]] %</li></ul>";

        MailTextPlaceholders.FindInBody(body).Should().Equal("BriefAnrede", "Sachbearbeiter", "TelDirekt", "Eigenes_Feld2", "Rabatt");
        MailTextPlaceholders.FindUnknownInBody(body).Should().Equal("Eigenes_Feld2");
        MailTextPlaceholders.FindSplitInBody(body).Should().BeEmpty();
        MailTextPlaceholders.FindInBody(null).Should().BeEmpty();
        MailTextPlaceholders.FindInBody(string.Empty).Should().BeEmpty();
        MailTextPlaceholders.FindSplitInBody(null).Should().BeEmpty();
    }

    [Fact]
    public void Ein_durch_Formatierung_zerrissener_Platzhalter_gilt_nicht_als_unbekannt_und_wird_gemeldet()
    {
        const string body = "<p>[[Brief<strong>Anrede</strong>]] und [[Sachbearbeiter]]</p>";

        MailTextPlaceholders.FindInBody(body).Should().Equal("BriefAnrede", "Sachbearbeiter");
        MailTextPlaceholders.FindUnknownInBody(body).Should().BeEmpty("im reinen Text steht der Platzhalter vollständig da");
        MailTextPlaceholders.FindSplitInBody(body).Should().Equal("BriefAnrede");
    }

    [Fact]
    public void FindSplitInBody_zaehlt_die_Vorkommen()
    {
        const string body = "<p>[[Rabatt]] % und noch einmal [[Ra<em>batt</em>]] %, dazu <u>[[TelDirekt]]</u></p>";

        MailTextPlaceholders.FindInBody(body).Should().Equal("Rabatt", "TelDirekt");
        MailTextPlaceholders.FindSplitInBody(body).Should().Equal(
            new[] { "Rabatt" },
            "ein Vorkommen ist ganz, das andere zerrissen; ein als Ganzes ausgezeichneter Platzhalter ist nicht zerrissen");
    }

    [Fact]
    public void Text_ueber_zwei_Absaetze_ist_kein_Platzhalter()
    {
        const string body = "<p>[[Brief</p><p>Anrede]]</p>";

        MailTextPlaceholders.FindInBody(body).Should().BeEmpty();
        MailTextPlaceholders.FindSplitInBody(body).Should().BeEmpty();
    }

    [Fact]
    public void FillBody_ersetzt_alle_Vorkommen_und_laesst_die_Formatierung_stehen()
    {
        const string body =
            "<p>[[BriefAnrede]]</p>"
            + "<p>bei Fragen: <strong>[[Sachbearbeiter]]</strong>, Tel. [[TelDirekt]] / [[EMail]].</p>"
            + "<ul><li>[[Sachbearbeiter]]</li></ul>";

        var result = MailTextPlaceholders.FillBody(body, Values(
            ("BriefAnrede", "Sehr geehrte Frau Muster"),
            ("Sachbearbeiter", "Anna Beispiel"),
            ("TelDirekt", "044 000 00 00"),
            ("EMail", "anna@example.ch")));

        result.Text.Should().Be(
            "<p>Sehr geehrte Frau Muster</p>"
            + "<p>bei Fragen: <strong>Anna Beispiel</strong>, Tel. 044 000 00 00 / anna@example.ch.</p>"
            + "<ul><li>Anna Beispiel</li></ul>");
        result.Unresolved.Should().BeEmpty();
        result.Split.Should().BeEmpty();
    }

    [Fact]
    public void FillBody_maskiert_die_Werte()
    {
        var result = MailTextPlaceholders.FillBody(
            "<p>[[BriefAnrede]]</p><p>[[Sachbearbeiter]]</p>",
            Values(("BriefAnrede", "Sehr geehrte Frau <b>Muster</b> & Co."), ("Sachbearbeiter", "<script>alert(1)</script>")));

        result.Text.Should().Be(
            "<p>Sehr geehrte Frau &lt;b&gt;Muster&lt;/b&gt; &amp; Co.</p>"
            + "<p>&lt;script&gt;alert(1)&lt;/script&gt;</p>",
            "ein Wert ist reiner Text und erscheint in der Mail Zeichen für Zeichen");
        result.Text.Should().NotContain("<b>").And.NotContain("<script");
        RichText.Sanitize(result.Text).Should().Be(result.Text, "das Ergebnis ist geprüfter formatierter Text");
        RichText.ToPlainText(result.Text).Should().Contain("Sehr geehrte Frau <b>Muster</b> & Co.");
    }

    [Fact]
    public void FillBody_ersetzt_einen_zerrissenen_Platzhalter_nicht_und_meldet_ihn()
    {
        const string body = "<p>[[Brief<strong>Anrede</strong>]] und [[Sachbearbeiter]]</p>";

        var result = MailTextPlaceholders.FillBody(body, Values(("BriefAnrede", "Guten Tag"), ("Sachbearbeiter", "Anna")));

        result.Text.Should().Be("<p>[[Brief<strong>Anrede</strong>]] und Anna</p>");
        result.Split.Should().Equal("BriefAnrede");
        result.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void FillBody_ersetzt_einen_als_Ganzes_ausgezeichneten_Platzhalter()
    {
        var result = MailTextPlaceholders.FillBody(
            "<p><strong>[[BriefAnrede]]</strong>,</p>",
            Values(("BriefAnrede", "Guten Tag")));

        result.Text.Should().Be("<p><strong>Guten Tag</strong>,</p>", "der Wert trägt die Auszeichnung des Platzhalters");
        result.Split.Should().BeEmpty();
    }

    [Fact]
    public void FillBody_laesst_Platzhalter_ohne_Wert_stehen_und_meldet_sie()
    {
        var result = MailTextPlaceholders.FillBody(
            "<p>[[BriefAnrede]] [[Zahlungskondition]] [[Unbekannt]] [[Zahlungskondition]]</p>",
            Values(("BriefAnrede", "Guten Tag")));

        result.Text.Should().Be("<p>Guten Tag [[Zahlungskondition]] [[Unbekannt]] [[Zahlungskondition]]</p>");
        result.Unresolved.Should().Equal("Zahlungskondition", "Unbekannt");
    }

    [Fact]
    public void FillBody_ersetzt_einen_Eintrag_ohne_Wert_durch_nichts()
    {
        var result = MailTextPlaceholders.FillBody("<p>Tel. [[TelDirekt]].</p>", Values(("TelDirekt", null)));

        result.Text.Should().Be("<p>Tel. .</p>");
        result.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void FillBody_unterscheidet_Gross_und_Kleinschreibung()
    {
        var caseInsensitive = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["rabatt"] = "5" };

        var result = MailTextPlaceholders.FillBody("<p>[[Rabatt]] % / [[rabatt]] %</p>", caseInsensitive);

        result.Text.Should().Be("<p>[[Rabatt]] % / 5 %</p>");
        result.Unresolved.Should().Equal("Rabatt");
    }

    [Fact]
    public void FillBody_ersetzt_eingesetzte_Werte_nicht_noch_einmal()
    {
        var result = MailTextPlaceholders.FillBody(
            "<p>[[BriefAnrede]] [[Sachbearbeiter]]</p>",
            Values(("BriefAnrede", "[[Sachbearbeiter]]"), ("Sachbearbeiter", "Anna")));

        result.Text.Should().Be("<p>[[Sachbearbeiter]] Anna</p>");
    }

    [Fact]
    public void FillBody_laesst_Text_ohne_Platzhalter_und_fast_Platzhalter_unveraendert()
    {
        const string body = "<p>Preis [netto] [[ Rabatt ]] [[Rabatt] ]] <strong>fett</strong> &amp; Co.</p>";

        var result = MailTextPlaceholders.FillBody(body, Values(("Rabatt", "5")));

        result.Text.Should().Be(body);
        result.Unresolved.Should().BeEmpty();
        result.Split.Should().BeEmpty();
    }

    [Fact]
    public void FillBody_nimmt_reinen_Text_als_einen_Absatz_und_prueft_die_Vorlage()
    {
        var plain = MailTextPlaceholders.FillBody("Guten Tag [[BriefAnrede]]", Values(("BriefAnrede", "Frau Muster")));
        var foreignMarkup = MailTextPlaceholders.FillBody(
            "<p onclick=\"x()\">[[BriefAnrede]]</p><script>alert(1)</script>",
            Values(("BriefAnrede", "Frau Muster")));

        plain.Text.Should().Be("<p>Guten Tag Frau Muster</p>");
        foreignMarkup.Text.Should().Be("<p>Frau Muster</p>", "das Ergebnis ist immer geprüfter formatierter Text");
    }

    [Fact]
    public void FillBody_mit_leerer_Vorlage_liefert_leeren_Text()
    {
        var fromNull = MailTextPlaceholders.FillBody(null, Values());

        fromNull.Text.Should().BeEmpty();
        fromNull.Unresolved.Should().BeEmpty();
        fromNull.Split.Should().BeEmpty();
        MailTextPlaceholders.FillBody(string.Empty, Values()).Text.Should().BeEmpty();
        MailTextPlaceholders.FillBody("<p> </p>", Values()).Text.Should().BeEmpty("ein Text ohne sichtbares Zeichen ist leer");
    }

    [Fact]
    public void Fuellen_verlangt_ein_Verzeichnis()
    {
        var title = () => MailTextPlaceholders.FillTitle("x", null!);
        var body = () => MailTextPlaceholders.FillBody("<p>x</p>", null!);

        title.Should().Throw<ArgumentNullException>();
        body.Should().Throw<ArgumentNullException>();
    }
}
