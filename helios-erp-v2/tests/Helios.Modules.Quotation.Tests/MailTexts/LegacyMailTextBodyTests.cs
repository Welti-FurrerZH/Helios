using FluentAssertions;
using Helios.Modules.Quotation.Domain.MailTexts;

namespace Helios.Modules.Quotation.Tests.MailTexts;

public sealed class LegacyMailTextBodyTests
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

    [Fact]
    public void Detect_erkennt_die_Form()
    {
        LegacyMailTextBody.Detect(PlainRtf).Should().Be(LegacyMailTextFormat.Rtf);
        LegacyMailTextBody.Detect("  <p>Guten Tag</p>").Should().Be(LegacyMailTextFormat.Html);
        LegacyMailTextBody.Detect("Guten Tag, a < b").Should().Be(LegacyMailTextFormat.Plain);
        LegacyMailTextBody.Detect(null).Should().Be(LegacyMailTextFormat.Plain);
    }

    [Fact]
    public void Rtf_ohne_Auszeichnung_wird_ohne_Verlust_zu_reinem_Text()
    {
        var result = LegacyMailTextBody.Convert(PlainRtf);

        result.Format.Should().Be(LegacyMailTextFormat.Rtf);
        result.Text.Should().Be("[[BriefAnrede]]\n\nBesten Dank für Ihre Anfrage.\tGrüsse\n[[Sachbearbeiter]]");
        result.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Platzhalter_bleiben_erhalten_auch_wenn_sie_ausgezeichnet_sind()
    {
        const string rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\colortbl ;\red255\green0\blue0;}\pard\f0\fs20 Rabatt: {\b [[Rabatt]]} %, \cf1 rot\cf0 , \i kursiv\i0\par}";

        var result = LegacyMailTextBody.Convert(rtf);

        result.Text.Should().Be("Rabatt: [[Rabatt]] %, rot, kursiv");
        result.LostFormatting.Should().BeEquivalentTo("fett", "Schriftfarbe", "kursiv");
    }

    [Fact]
    public void Verlorene_Formatierung_wird_benannt()
    {
        const string rtf =
            @"{\rtf1\ansi\pard\qc\fs20 Titel\par\pard\fs28\ul gross\ulnone\par"
            + @"{\pict\wmetafile8 0100090000}\par"
            + @"\trowd\cellx1000\cellx2000 A\cell B\cell\row\pard\par}";

        var result = LegacyMailTextBody.Convert(rtf);

        result.Text.Should().Be("Titel\ngross\n\nA\tB");
        result.LostFormatting.Should().BeEquivalentTo("Ausrichtung", "Schriftgrösse", "unterstrichen", "Bild", "Tabelle");
    }

    [Fact]
    public void Link_behaelt_seine_Adresse_hinter_dem_Text()
    {
        const string rtf =
            @"{\rtf1\ansi\pard Mehr unter {\field{\*\fldinst{HYPERLINK ""https://www.example.ch/agb""}}{\fldrslt{\ul\cf1 unseren AGB}}}.\par"
            + @"{\field{\*\fldinst{HYPERLINK ""mailto:info@example.ch""}}{\fldrslt{info@example.ch}}}\par}";

        var result = LegacyMailTextBody.Convert(rtf);

        result.Text.Should().Be("Mehr unter unseren AGB <https://www.example.ch/agb>.\ninfo@example.ch");
        result.LostFormatting.Should().Contain("Link (Adresse steht hinter dem Text)");
    }

    [Fact]
    public void Sonderzeichen_und_Unicode_werden_gelesen()
    {
        const string rtf = @"{\rtf1\ansi\uc1 \'80 100.\emdash  \ldblquote Zitat\rdblquote  \{x\} \\ \u252?\~a\line b}";

        LegacyMailTextBody.ToPlainText(rtf).Should().Be("€ 100.— “Zitat” {x} \\ ü a\nb");
    }

    [Fact]
    public void Html_und_reiner_Text()
    {
        var html = LegacyMailTextBody.Convert("<html><body><p>Guten Tag</p><p><b>Freundliche</b> Gr&uuml;sse<br>[[Sachbearbeiter]]</p></body></html>");
        var plain = LegacyMailTextBody.Convert("Zeile 1  \r\nZeile 2\r\n\r\n");

        html.Format.Should().Be(LegacyMailTextFormat.Html);
        html.Text.Should().Be("Guten Tag\nFreundliche Grüsse\n[[Sachbearbeiter]]");
        html.LostFormatting.Should().Equal("HTML-Auszeichnung");
        plain.Format.Should().Be(LegacyMailTextFormat.Plain);
        plain.Text.Should().Be("Zeile 1\nZeile 2");
        plain.LostFormatting.Should().BeEmpty();
    }

    [Fact]
    public void Leere_Quelle_ergibt_leeren_Text()
    {
        LegacyMailTextBody.Convert(null).Text.Should().BeEmpty();
        LegacyMailTextBody.Convert(string.Empty).LostFormatting.Should().BeEmpty();
        LegacyMailTextBody.ToPlainText(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\pard\par}").Should().BeEmpty();
    }
}
