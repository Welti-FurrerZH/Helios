using FluentAssertions;
using Helios.Modules.Document.Domain.TextBlocks;

namespace Helios.Modules.Document.Tests.TextBlocks;

public sealed class LegacyTextBlockTextTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Ohne_Text_ist_das_Ergebnis_leer(string? source)
    {
        LegacyTextBlockText.ToPlainText(source).Should().BeEmpty();
        LegacyTextBlockText.IsRtf(source).Should().BeFalse();
    }

    [Fact]
    public void Reiner_Text_bleibt_bis_auf_Zeilenenden_und_Leerraum_am_Rand_unveraendert()
    {
        var source = "  Zahlbar innert 30 Tagen.  \r\nPreise <exkl.> MwSt. & Spesen\r\n\r\n";

        LegacyTextBlockText.IsRtf(source).Should().BeFalse();
        LegacyTextBlockText.ToPlainText(source).Should().Be("Zahlbar innert 30 Tagen.\nPreise <exkl.> MwSt. & Spesen");
    }

    [Fact]
    public void Rtf_wird_erkannt_auch_mit_Leerraum_davor()
    {
        LegacyTextBlockText.IsRtf("  \r\n{\\rtf1\\ansi Text}").Should().BeTrue();
        LegacyTextBlockText.IsRtf("{rtf1 Text}").Should().BeFalse();
    }

    [Fact]
    public void Rtf_Absaetze_werden_zu_Zeilenumbruechen_und_Schrifttabellen_entfallen()
    {
        var source =
            @"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil Arial;}}{\colortbl ;\red255\green0\blue0;}"
            + @"\viewkind4\uc1\pard\f0\fs20 Sehr geehrte Damen und Herren\par Gr\'fcsse aus Z\'fcrich\par}";

        LegacyTextBlockText.ToPlainText(source).Should().Be("Sehr geehrte Damen und Herren\nGrüsse aus Zürich");
    }

    [Fact]
    public void Rtf_Formatierung_geht_verloren_der_Text_bleibt()
    {
        var source = @"{\rtf1\ansi Dies ist {\b fett}, {\i kursiv} und {\cf1\ul farbig unterstrichen}.\par}";

        LegacyTextBlockText.ToPlainText(source).Should().Be("Dies ist fett, kursiv und farbig unterstrichen.");
    }

    [Fact]
    public void Rtf_Unicode_Zeichen_werden_uebernommen_und_ihr_Ersatzzeichen_entfaellt()
    {
        var source = @"{\rtf1\ansi\uc1 Preis: 100 \u8364?\par}";

        LegacyTextBlockText.ToPlainText(source).Should().Be("Preis: 100 €");
    }

    [Fact]
    public void Rtf_Tabulatoren_und_Sonderzeichen_bleiben_erhalten()
    {
        var source = @"{\rtf1\ansi A\tab B\line \bullet  Punkt \endash  Ende \{x\} \\ \'80\par}";

        LegacyTextBlockText.ToPlainText(source).Should().Be("A\tB\n• Punkt – Ende {x} \\ €");
    }

    [Fact]
    public void Rtf_Bilder_und_ignorierbare_Ziele_liefern_keinen_Text()
    {
        var source = @"{\rtf1\ansi Vor{\pict\wmetafile8 010009000003}{\*\generator Riched20 10.0;}Nach\par}";

        LegacyTextBlockText.ToPlainText(source).Should().Be("VorNach");
    }

    [Fact]
    public void Rtf_ohne_Text_ergibt_einen_leeren_Text()
    {
        var source = @"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil Arial;}}\viewkind4\uc1\pard\f0\fs20\par}";

        LegacyTextBlockText.ToPlainText(source).Should().BeEmpty();
    }
}
