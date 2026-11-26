using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Notices;

namespace Helios.Modules.SystemAdmin.Tests.Notices;

public sealed class LegacyNoticeTextTests
{
    // So speichert das RichTextBox-Feld des Altsystems einen Text mit zwei Absätzen.
    private const string RichTextBoxSample =
        "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang2055{\\fonttbl{\\f0\\fnil\\fcharset0 Microsoft Sans Serif;}}\r\n"
        + "{\\colortbl ;\\red255\\green0\\blue0;}\r\n"
        + "\\viewkind4\\uc1\\pard\\f0\\fs17 Betriebsferien vom 24.12. bis 2.1.\\par\r\n"
        + "\\cf1\\b Das B\\'fcro bleibt geschlossen.\\b0\\cf0\\par\r\n"
        + "}\r\n";

    [Theory]
    [InlineData(null, LegacyTextFormat.Plain)]
    [InlineData("", LegacyTextFormat.Plain)]
    [InlineData("Nur Text, 3 < 5 und a > b.", LegacyTextFormat.Plain)]
    [InlineData("  {\\rtf1\\ansi Text}", LegacyTextFormat.Rtf)]
    [InlineData("<p>Absatz</p>", LegacyTextFormat.Html)]
    [InlineData("Zeile<br/>Zeile", LegacyTextFormat.Html)]
    public void Detect_erkennt_die_Form(string? source, LegacyTextFormat expected)
    {
        LegacyNoticeText.Detect(source).Should().Be(expected);
    }

    [Fact]
    public void Rtf_des_Altsystems_wird_zu_reinem_Text_mit_Zeilenumbruechen()
    {
        LegacyNoticeText.ToPlainText(RichTextBoxSample)
            .Should().Be("Betriebsferien vom 24.12. bis 2.1.\nDas Büro bleibt geschlossen.");
    }

    [Fact]
    public void Rtf_Sonderzeichen_Unicode_und_Tabulatoren_bleiben_erhalten()
    {
        const string rtf =
            "{\\rtf1\\ansi\\uc1 Preis: 5 \\'80\\tab \\u8364?\\line \\{Klammern\\} und \\\\ \\endash  \\ldblquote Zitat\\rdblquote\\par}";

        LegacyNoticeText.ToPlainText(rtf)
            .Should().Be("Preis: 5 €\t€\n{Klammern} und \\ – “Zitat”");
    }

    [Fact]
    public void Rtf_Bilder_und_ignorierbare_Gruppen_ergeben_keinen_Text()
    {
        const string rtf =
            "{\\rtf1\\ansi{\\*\\generator Riched20 10.0;}{\\info{\\author Max Muster}}Vorher{\\pict\\wmetafile8 010009000003}Nachher\\par}";

        LegacyNoticeText.ToPlainText(rtf).Should().Be("VorherNachher");
    }

    [Fact]
    public void Html_wird_zu_reinem_Text()
    {
        const string html =
            "<html><head><style>p { color: red; }</style></head><body><p>Erste &amp; zweite Zeile</p>"
            + "<script>alert('x')</script><div>Dritte<br>Vierte &uuml;</div></body></html>";

        LegacyNoticeText.ToPlainText(html).Should().Be("Erste & zweite Zeile\nDritte\nVierte ü");
    }

    [Fact]
    public void Reiner_Text_bleibt_bis_auf_Zeilenenden_und_Rand_unveraendert()
    {
        LegacyNoticeText.ToPlainText("  Zeile 1  \r\nZeile 2\r\n\r\n").Should().Be("Zeile 1\nZeile 2");
        LegacyNoticeText.ToPlainText(null).Should().BeEmpty();
    }

    [Fact]
    public void Unvollstaendiges_Rtf_fuehrt_nicht_zu_einem_Fehler()
    {
        LegacyNoticeText.ToPlainText("{\\rtf1\\ansi Text ohne Ende\\").Should().Be("Text ohne Ende");
        LegacyNoticeText.ToPlainText("{\\rtf1 Text}}}} danach\\'").Should().Be("Text danach");
    }
}
