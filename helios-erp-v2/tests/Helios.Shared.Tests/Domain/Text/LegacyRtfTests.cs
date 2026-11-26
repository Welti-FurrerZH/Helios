using FluentAssertions;
using Helios.Shared.Domain.Text;

namespace Helios.Shared.Tests.Domain.Text;

public sealed class LegacyRtfTests
{
    /// <summary>So speichert das RichTextBox-Feld des Altsystems einen Text ohne Auszeichnung.</summary>
    private const string PlainRtf =
        @"{\rtf1\ansi\ansicpg1252\deff0\deflang2055{\fonttbl{\f0\fnil\fcharset0 Arial;}}" + "\r\n"
        + @"{\*\generator Riched20 10.0.19041}\viewkind4\uc1 " + "\r\n"
        + @"\pard\f0\fs20 [[BriefAnrede]]\par" + "\r\n"
        + @"\par" + "\r\n"
        + @"Besten Dank f\'fcr Ihre Anfrage.\tab Gr\u252?sse\par" + "\r\n"
        + @"[[Sachbearbeiter]]\par" + "\r\n"
        + "}\r\n";

    /// <summary>Das Ergebnis ist immer schon in Normalform.</summary>
    private static LegacyRichText Convert(string? source)
    {
        var result = LegacyRtf.ToRichText(source);

        RichText.Sanitize(result.RichText).Should().Be(result.RichText);
        return result;
    }

    [Fact]
    public void IsRtf_erkennt_RTF_auch_mit_Leerraum_davor()
    {
        LegacyRtf.IsRtf(PlainRtf).Should().BeTrue();
        LegacyRtf.IsRtf("  \r\n{\\rtf1\\ansi Text}").Should().BeTrue();
        LegacyRtf.IsRtf("{rtf1 Text}").Should().BeFalse();
        LegacyRtf.IsRtf("<p>Text</p>").Should().BeFalse();
        LegacyRtf.IsRtf(string.Empty).Should().BeFalse();
        LegacyRtf.IsRtf(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Ohne_Quelle_ist_das_Ergebnis_leer(string? source)
    {
        var result = Convert(source);

        result.RichText.Should().BeEmpty();
        result.WasRtf.Should().BeFalse();
        result.LostFormatting.Should().BeEmpty();
        result.HadPictures.Should().BeFalse();
    }

    [Fact]
    public void Rtf_ohne_Auszeichnung_wird_ohne_Verlust_zu_Absaetzen()
    {
        var result = Convert(PlainRtf);

        result.RichText.Should().Be(
            "<p>[[BriefAnrede]]</p><p></p><p>Besten Dank für Ihre Anfrage.\tGrüsse</p><p>[[Sachbearbeiter]]</p>");
        result.WasRtf.Should().BeTrue();
        result.LostFormatting.Should().BeEmpty();
        result.HadPictures.Should().BeFalse();
        RichText.ToPlainText(result.RichText).Should().Be("[[BriefAnrede]]\n\nBesten Dank für Ihre Anfrage.\tGrüsse\n[[Sachbearbeiter]]");
    }

    [Fact]
    public void Rtf_ohne_Text_ergibt_leeren_Text()
    {
        var result = Convert(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil Arial;}}\viewkind4\uc1\pard\f0\fs20\par}");

        result.RichText.Should().BeEmpty();
        result.WasRtf.Should().BeTrue();
        result.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Fett_kursiv_und_unterstrichen_bleiben_erhalten_und_enden_mit_der_Gruppe()
    {
        var result = Convert(
            @"{\rtf1\ansi\pard Dies ist {\b fett}, {\i kursiv}, \ul unterstrichen\ulnone  und {\b\i beides}.\par \b an \b0 aus\par}");

        result.RichText.Should().Be(
            "<p>Dies ist <strong>fett</strong>, <em>kursiv</em>, <u>unterstrichen</u> und <strong><em>beides</em></strong>.</p>"
            + "<p><strong>an </strong>aus</p>");
        result.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Auszeichnung_gilt_ueber_Absaetze_und_Zeilenumbrueche_hinweg_bis_zum_Ende_der_Gruppe()
    {
        Convert(@"{\rtf1\ansi {\b Titel\par Zeile}\par normal\par}").RichText
            .Should().Be("<p><strong>Titel</strong></p><p><strong>Zeile</strong></p><p>normal</p>");
        Convert(@"{\rtf1\ansi {\b Zeile 1\line Zeile 2}\par}").RichText
            .Should().Be("<p><strong>Zeile 1<br>Zeile 2</strong></p>");
    }

    [Fact]
    public void Auszeichnung_wird_mit_Null_und_plain_ausgeschaltet()
    {
        Convert(@"{\rtf1\ansi \b fett\b0  normal \i kursiv\i0  \ul unter\ul0  Ende\par}").RichText
            .Should().Be("<p><strong>fett</strong> normal <em>kursiv</em> <u>unter</u> Ende</p>");
        Convert(@"{\rtf1\ansi \b\i beides \plain normal\par}").RichText
            .Should().Be("<p><strong><em>beides </em></strong>normal</p>");
    }

    [Fact]
    public void Platzhalter_bleiben_erhalten_auch_wenn_sie_ausgezeichnet_sind()
    {
        var result = Convert(
            @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\colortbl ;\red255\green0\blue0;}\pard\f0\fs20 Rabatt: {\b [[Rabatt]]} %, \cf1 rot\cf0 , \i kursiv\i0\par}");

        result.RichText.Should().Be("<p>Rabatt: <strong>[[Rabatt]]</strong> %, rot, <em>kursiv</em></p>");
        result.LostFormatting.Should().Equal("Schriftfarbe");
    }

    [Fact]
    public void Aufzaehlung_des_RichTextBox_Feldes_wird_eine_Liste()
    {
        var result = Convert(
            @"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fnil\fcharset0 Arial;}{\f1\fnil\fcharset2 Symbol;}}"
            + @"\viewkind4\uc1\pard\f0\fs20 Leistungen:\par" + "\r\n"
            + @"\pard{\pntext\f1\'B7\tab}{\*\pn\pnlvlblt\pnf1\pnindent0{\pntxtb\'B7}}\fi-360\li360 Transport\par" + "\r\n"
            + @"{\pntext\f1\'B7\tab}Montage {\b vor Ort}\par" + "\r\n"
            + @"\pard Ende\par" + "\r\n"
            + "}");

        result.RichText.Should().Be("<p>Leistungen:</p><ul><li>Transport</li><li>Montage <strong>vor Ort</strong></li></ul><p>Ende</p>");
        result.LostFormatting.Should().BeEmpty();
        RichText.ToPlainText(result.RichText).Should().Be("Leistungen:\n• Transport\n• Montage vor Ort\nEnde");
    }

    [Fact]
    public void Nummerierung_des_RichTextBox_Feldes_wird_eine_nummerierte_Liste()
    {
        var result = Convert(
            @"{\rtf1\ansi\pard{\pntext\f0 1.\tab}{\*\pn\pnlvlbody\pnf0\pnindent0\pnstart1\pndec{\pntxta.}}\fi-360\li360 Eins\par"
            + @"{\pntext\f0 2.\tab}Zwei\par\pard Schluss\par}");

        result.RichText.Should().Be("<ol><li>Eins</li><li>Zwei</li></ol><p>Schluss</p>");
        result.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Liste_im_Stil_von_Word_wird_am_Aufzaehlungstext_erkannt()
    {
        Convert(
                @"{\rtf1\ansi{\fonttbl{\f0 Arial;}{\f2\fnil\fcharset2 Wingdings;}}\pard\plain\ls1\ilvl0 "
                + @"{\listtext\pard\plain\f2 \'a7\tab}Punkt eins\par{\listtext\pard\plain\f2 \'a7\tab}Punkt zwei\par\pard\plain Normal\par}")
            .RichText.Should().Be("<ul><li>Punkt eins</li><li>Punkt zwei</li></ul><p>Normal</p>");
        Convert(@"{\rtf1\ansi\pard\ls2 {\listtext 1.\tab}Erstens\par{\listtext 2.\tab}Zweitens\par\pard Text\par}")
            .RichText.Should().Be("<ol><li>Erstens</li><li>Zweitens</li></ol><p>Text</p>");
    }

    [Fact]
    public void Von_Hand_gesetzte_Aufzaehlungszeichen_der_Symbolschrift_werden_eine_Liste()
    {
        var result = Convert(
            @"{\rtf1\ansi{\fonttbl{\f0 Arial;}{\f1\fcharset2 Symbol;}}\pard\f1\'b7\tab\f0 Erster\par\f1\'b7\tab\f0 Zweiter\par"
            + @"\pard\f0 Text \bullet  mitten\par\bullet\par}");

        result.RichText.Should().Be("<ul><li>Erster</li><li>Zweiter</li></ul><p>Text • mitten</p><p>•</p>");
        result.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Sonderzeichen_Codepage_1252_und_Unicode_werden_gelesen()
    {
        // «\u» und die Zahl stehen getrennt, damit kein Werkzeug daraus ein einzelnes Zeichen macht.
        Convert(@"{\rtf1\ansi\uc1 \'80 100.\emdash  \ldblquote Zitat\rdblquote  \{x\} \\ \u252?\~a\line b \'fc \u" + "8364?}").RichText
            .Should().Be("<p>€ 100.— “Zitat” {x} \\ ü\x00A0a<br>b ü €</p>");
        Convert(@"{\rtf1\ansi\uc2 Preis \u" + @"8364??10 \'e4\'f6\'fc\'c4\'d6\'dc \'ab\'bb \'85 \'96\par}").RichText
            .Should().Be("<p>Preis €10 äöüÄÖÜ «» … –</p>");
        Convert(@"{\rtf1 \u-10179?\u-8703? ok}").RichText.Should().Be("<p>😁 ok</p>");
    }

    [Fact]
    public void Zeichen_mit_Bedeutung_in_HTML_werden_maskiert()
    {
        var result = Convert(@"{\rtf1\ansi a < b & c > d <script>alert(1)</script> &amp;\par}");

        result.RichText.Should().Be("<p>a &lt; b &amp; c &gt; d &lt;script&gt;alert(1)&lt;/script&gt; &amp;amp;</p>");
        RichText.ToPlainText(result.RichText).Should().Be("a < b & c > d <script>alert(1)</script> &amp;");
    }

    [Fact]
    public void Verlorene_Formatierung_wird_benannt()
    {
        var result = Convert(
            @"{\rtf1\ansi{\fonttbl{\f0 Arial;}{\f1 Times New Roman;}}{\colortbl ;\red255\green0\blue0;\red0\green0\blue0;}"
            + @"\pard\qc\f0\fs20 Titel\par\pard\fs28\cf1 gross und rot\cf0\par\cf2 schwarz\par"
            + @"{\pict\wmetafile8 0100090000}\par\f1 andere Schrift\par"
            + @"\trowd\cellx1000\cellx2000 A\cell B\cell\row\pard Ende\par}");

        result.RichText.Should().Be(
            "<p>Titel</p><p>gross und rot</p><p>schwarz</p><p></p><p>andere Schrift</p><p>A\tB</p><p>Ende</p>");
        result.LostFormatting.Should().BeEquivalentTo("Ausrichtung", "Bild", "Schriftart", "Schriftfarbe", "Schriftgrösse", "Tabelle");
        result.LostFormatting.Should().BeInAscendingOrder(StringComparer.Ordinal).And.OnlyHaveUniqueItems();
        result.HadPictures.Should().BeTrue();
    }

    [Fact]
    public void Weitere_verlorene_Formatierung()
    {
        var result = Convert(
            @"{\rtf1\ansi{\colortbl ;\red255\green255\blue0;}\pard a {\strike b} {\highlight1 c} {\super d}\par}");

        result.RichText.Should().Be("<p>a b c d</p>");
        result.LostFormatting.Should().BeEquivalentTo("durchgestrichen", "Hintergrundfarbe", "hoch-/tiefgestellt");
    }

    [Fact]
    public void Schwarze_Schrift_und_eine_einzige_Schrift_gelten_nicht_als_Verlust()
    {
        var result = Convert(
            @"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}}{\colortbl ;\red0\green0\blue0;}\pard\f0\fs20\cf1 Text\par\cf0 weiter\par}");

        result.RichText.Should().Be("<p>Text</p><p>weiter</p>");
        result.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Bilder_und_ignorierbare_Ziele_liefern_keinen_Text()
    {
        var result = Convert(@"{\rtf1\ansi Vor{\pict\wmetafile8 010009000003}{\*\generator Riched20 10.0;}{\*\unbekannt x}Nach\par}");

        result.RichText.Should().Be("<p>VorNach</p>");
        result.HadPictures.Should().BeTrue();
        result.LostFormatting.Should().Equal("Bild");
    }

    [Fact]
    public void Link_behaelt_seine_Adresse_in_Klammern_hinter_dem_Text()
    {
        var result = Convert(
            @"{\rtf1\ansi\pard Mehr unter {\field{\*\fldinst{HYPERLINK ""https://www.example.ch/agb""}}{\fldrslt{\ul unseren AGB}}}.\par"
            + @"{\field{\*\fldinst{HYPERLINK ""mailto:info@example.ch""}}{\fldrslt{info@example.ch}}}\par}");

        result.RichText.Should().Be("<p>Mehr unter <u>unseren AGB</u> (https://www.example.ch/agb).</p><p>info@example.ch</p>");
        result.LostFormatting.Should().Equal("Link");
    }

    [Fact]
    public void Eingabe_die_kein_RTF_ist_reiner_Text()
    {
        var result = Convert("  Zahlbar innert 30 Tagen.  \r\nPreise <exkl.> MwSt. & Spesen, a < b\r\n\r\n");

        result.RichText.Should().Be("<p>Zahlbar innert 30 Tagen.</p><p>Preise &lt;exkl.&gt; MwSt. &amp; Spesen, a &lt; b</p>");
        result.WasRtf.Should().BeFalse();
        result.LostFormatting.Should().BeEmpty();
        result.HadPictures.Should().BeFalse();
        RichText.ToPlainText(result.RichText).Should().Be("Zahlbar innert 30 Tagen.\nPreise <exkl.> MwSt. & Spesen, a < b");
    }

    [Fact]
    public void Eingabe_die_kein_RTF_ist_HTML()
    {
        var result = Convert("<html><body><p>Guten Tag</p><p><b>Freundliche</b> Gr&uuml;sse<br>[[Sachbearbeiter]]</p></body></html>");

        result.RichText.Should().Be("<p>Guten Tag</p><p><strong>Freundliche</strong> Grüsse<br>[[Sachbearbeiter]]</p>");
        result.WasRtf.Should().BeFalse();
        result.LostFormatting.Should().BeEmpty();
        result.HadPictures.Should().BeFalse();
    }

    [Fact]
    public void HTML_aus_dem_Altsystem_meldet_Verluste_und_behaelt_die_Adresse_eines_Links()
    {
        var result = Convert(
            "<p align=\"center\"><font color=\"red\" face=\"Arial\">Rot</font> <a href=\"https://www.example.ch\">Seite</a>"
            + "<img src=\"logo.png\"> <a href=\"mailto:info@example.ch\">info@example.ch</a></p><script>alert(1)</script>");

        result.RichText.Should().Be("<p>Rot Seite (https://www.example.ch) info@example.ch</p>");
        result.WasRtf.Should().BeFalse();
        result.LostFormatting.Should().BeEquivalentTo("Ausrichtung", "Bild", "Link", "Schriftart", "Schriftfarbe");
        result.HadPictures.Should().BeTrue();
    }

    [Theory]
    [InlineData(@"{\rtf1\ansi Text {\b fett", "<p>Text <strong>fett</strong></p>")]
    [InlineData(@"{\rtf1\ansi Text\par", "<p>Text</p>")]
    [InlineData(@"{\rtf1\ansi Text\", "<p>Text</p>")]
    [InlineData(@"{\rtf1\ansi Text\bin99999999999 Rest}", "<p>Text</p>")]
    [InlineData(@"{\rtf1\ansi Text\fs99999999999999999999 gross\par}", "<p>Textgross</p>")]
    [InlineData(@"{\rtf1\ansi {\field{\*\fldinst{HYPERLINK ""https://x.ch", "")]
    [InlineData(@"{\rtf1\ansi{\fonttbl{\f0 Arial", "")]
    public void Beschaedigtes_RTF_wird_ohne_Ausnahme_gelesen(string source, string expected)
    {
        var result = Convert(source);

        result.RichText.Should().Be(expected);
        result.WasRtf.Should().BeTrue();
    }

    [Fact]
    public void Grosse_und_tief_verschachtelte_Quellen_werden_ohne_Ausnahme_gelesen()
    {
        Convert(@"{\rtf1 " + new string('{', 300_000) + "x").RichText.Should().Be("<p>x</p>");
        Convert(@"{\rtf1 x" + new string('}', 300_000)).RichText.Should().Be("<p>x</p>");
        Convert(@"{\rtf1 " + string.Concat(Enumerable.Repeat(@"{\b a}{\i b}", 50_000)) + "}").RichText
            .Should().StartWith("<p><strong>a</strong><em>b</em><strong>a</strong>").And.EndWith("<em>b</em></p>");
        Convert(@"{\rtf1 " + string.Concat(Enumerable.Repeat(@"Zeile\par ", 50_000)) + "}").RichText
            .Should().StartWith("<p>Zeile</p><p>Zeile</p>").And.EndWith("<p>Zeile</p>");
        Convert(@"{\rtf1 " + new string('\\', 300_001) + "}").RichText.Should().Be("<p>" + new string('\\', 150_000) + "}</p>");

        var act = () => LegacyRtf.ToRichText(@"{\rtf1\ansi\'f");
        act.Should().NotThrow();
    }
}
