using System.Text;
using FluentAssertions;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Tests.PrintLayouts;

/// <summary>Prüfung der Logos: Art an den ersten Bytes, Grösse aus dem Dateikopf, kaputte und falsche Dateien.</summary>
public sealed class PrintLayoutLogoImageTests
{
    private static string RuleOf(byte[] content) =>
        FluentActions.Invoking(() => PrintLayoutLogoImage.Inspect(content))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Png_wird_erkannt_und_seine_Groesse_gelesen()
    {
        PrintLayoutLogoImage.Inspect(TestImages.Png(width: 600, height: 200))
            .Should().Be(new PrintLayoutLogoInfo("image/png", 600, 200));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 16)]
    [InlineData(2, 8)]
    [InlineData(4, 16)]
    [InlineData(6, 8)]
    public void Png_mit_zulaessiger_Farbart_und_Farbtiefe_wird_angenommen(byte colorType, byte bitDepth)
    {
        PrintLayoutLogoImage.Inspect(TestImages.Png(colorType: colorType, bitDepth: bitDepth)).ContentType.Should().Be("image/png");
    }

    [Fact]
    public void Png_mit_Farbpalette_braucht_die_Palette()
    {
        PrintLayoutLogoImage.Inspect(TestImages.Png(colorType: 3, bitDepth: 8, withPalette: true)).PixelWidth.Should().Be(4);

        RuleOf(TestImages.Png(colorType: 3, bitDepth: 8, withPalette: false)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Jpeg_wird_erkannt_und_seine_Groesse_gelesen()
    {
        PrintLayoutLogoImage.Inspect(TestImages.Jpeg(width: 1024, height: 300))
            .Should().Be(new PrintLayoutLogoInfo("image/jpeg", 1024, 300));
    }

    [Theory]
    [InlineData(0xC0, 1)]
    [InlineData(0xC1, 3)]
    [InlineData(0xC2, 4)]
    public void Jpeg_Baseline_und_Progressive_werden_angenommen(byte frameMarker, byte components)
    {
        PrintLayoutLogoImage.Inspect(TestImages.Jpeg(frameMarker: frameMarker, components: components)).ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public void Leere_Datei_wird_abgelehnt()
    {
        RuleOf([]).Should().Be(PrintLayoutLogoImage.EmptyRule);
    }

    [Fact]
    public void Datei_ueber_einem_MB_wird_abgelehnt()
    {
        var png = TestImages.Png();
        var large = new byte[PrintLayoutLogoImage.MaxBytes + 1];
        png.CopyTo(large, 0);

        RuleOf(large).Should().Be(PrintLayoutLogoImage.TooLargeRule);
    }

    [Fact]
    public void Datei_von_genau_einem_MB_wird_geprueft_und_nicht_der_Groesse_wegen_abgelehnt()
    {
        // Gültiges PNG, danach Füllbytes bis genau 1 MB: Was nach dem Ende steht, stört die Prüfung nicht.
        var png = TestImages.Png();
        var padded = new byte[PrintLayoutLogoImage.MaxBytes];
        png.CopyTo(padded, 0);

        PrintLayoutLogoImage.Inspect(padded).ContentType.Should().Be("image/png");
    }

    [Theory]
    [InlineData("GIF89a\x0001\x0000\x0001\x0000")]
    [InlineData("%PDF-1.7\n")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")]
    [InlineData("BM6")]
    [InlineData("logo.png")]
    public void Andere_Formate_werden_an_den_ersten_Bytes_abgelehnt(string content)
    {
        RuleOf(Encoding.Latin1.GetBytes(content)).Should().Be(PrintLayoutLogoImage.FormatInvalidRule);
    }

    [Fact]
    public void Png_Signatur_allein_gilt_als_beschaedigt()
    {
        RuleOf([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Abgeschnittenes_Png_gilt_als_beschaedigt()
    {
        var png = TestImages.Png();

        RuleOf(png[..(png.Length - 5)]).Should().Be(PrintLayoutLogoImage.DamagedRule);
        RuleOf(TestImages.Png(withEnd: false)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Png_mit_falscher_Pruefsumme_gilt_als_beschaedigt()
    {
        RuleOf(TestImages.PngWithBrokenChecksum()).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Png_ohne_Bilddaten_gilt_als_beschaedigt()
    {
        RuleOf(TestImages.Png(withData: false)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void Png_ohne_Breite_oder_Hoehe_gilt_als_beschaedigt(int width, int height)
    {
        RuleOf(TestImages.Png(width: width, height: height)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(3, 16)]
    [InlineData(5, 8)]
    [InlineData(6, 1)]
    public void Png_mit_unzulaessiger_Farbart_oder_Farbtiefe_gilt_als_beschaedigt(byte colorType, byte bitDepth)
    {
        RuleOf(TestImages.Png(colorType: colorType, bitDepth: bitDepth, withPalette: true)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Png_mit_ueberlanger_Abschnittslaenge_gilt_als_beschaedigt()
    {
        var png = TestImages.Png();
        // Länge des IHDR-Abschnitts auf 0x7FFFFFFF setzen.
        png[8] = 0x7F;
        png[9] = 0xFF;
        png[10] = 0xFF;
        png[11] = 0xFF;

        RuleOf(png).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Theory]
    [InlineData(5001, 10)]
    [InlineData(10, 5001)]
    [InlineData(4500, 4500)]
    public void Zu_grosses_Bild_wird_abgelehnt(int width, int height)
    {
        RuleOf(TestImages.Png(width: width, height: height)).Should().Be(PrintLayoutLogoImage.DimensionsInvalidRule);
        RuleOf(TestImages.Jpeg(width: width, height: height)).Should().Be(PrintLayoutLogoImage.DimensionsInvalidRule);
    }

    [Fact]
    public void Bild_an_der_Grenze_wird_angenommen()
    {
        PrintLayoutLogoImage.Inspect(TestImages.Png(width: 5000, height: 3200)).PixelWidth.Should().Be(5000);
        PrintLayoutLogoImage.Inspect(TestImages.Jpeg(width: 3200, height: 5000)).PixelHeight.Should().Be(5000);
    }

    [Fact]
    public void Jpeg_Anfang_allein_gilt_als_beschaedigt()
    {
        RuleOf([0xFF, 0xD8, 0xFF]).Should().Be(PrintLayoutLogoImage.DamagedRule);
        RuleOf([0xFF, 0xD8, 0xFF, 0xE0, 0x00]).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Jpeg_ohne_Bildkopf_gilt_als_beschaedigt()
    {
        RuleOf(TestImages.Jpeg(withFrame: false)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Abgeschnittenes_Jpeg_gilt_als_beschaedigt()
    {
        var jpeg = TestImages.Jpeg();

        RuleOf(TestImages.Jpeg(withEnd: false)).Should().Be(PrintLayoutLogoImage.DamagedRule);
        RuleOf(jpeg[..20]).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Jpeg_mit_Abschnitt_ueber_das_Dateiende_gilt_als_beschaedigt()
    {
        var jpeg = TestImages.Jpeg();
        // Länge des APP0-Abschnitts (Bytes 4 und 5) auf 0xFFFF setzen.
        jpeg[4] = 0xFF;
        jpeg[5] = 0xFF;

        RuleOf(jpeg).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Theory]
    [InlineData(0xC3)]
    [InlineData(0xC9)]
    [InlineData(0xCA)]
    [InlineData(0xCF)]
    public void Jpeg_verlustfrei_oder_arithmetisch_wird_nicht_unterstuetzt(byte frameMarker)
    {
        RuleOf(TestImages.Jpeg(frameMarker: frameMarker)).Should().Be(PrintLayoutLogoImage.UnsupportedRule);
    }

    [Fact]
    public void Jpeg_mit_12_Bit_wird_nicht_unterstuetzt()
    {
        RuleOf(TestImages.Jpeg(frameMarker: 0xC1, precision: 12)).Should().Be(PrintLayoutLogoImage.UnsupportedRule);
        RuleOf(TestImages.Jpeg(components: 2)).Should().Be(PrintLayoutLogoImage.UnsupportedRule);
    }

    [Fact]
    public void Jpeg_ohne_Breite_gilt_als_beschaedigt()
    {
        RuleOf(TestImages.Jpeg(width: 0)).Should().Be(PrintLayoutLogoImage.DamagedRule);
    }

    [Fact]
    public void Png_Datei_mit_Jpeg_Endung_zaehlt_als_Png()
    {
        // Massgebend ist der Inhalt, nicht der Name: Die Prüfung kennt keinen Dateinamen.
        PrintLayoutLogoImage.LooksLikeImage(TestImages.Png()).Should().BeTrue();
        PrintLayoutLogoImage.LooksLikeImage(Encoding.ASCII.GetBytes("JFIF")).Should().BeFalse();
    }
}
