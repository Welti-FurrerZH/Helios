using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Barcodes;

namespace Helios.Shared.Printing.Tests.Barcodes;

/// <summary>QR-Code: Version zum Inhalt, Suchmuster, Grenzen.</summary>
public sealed class QrCodeMatrixTests
{
    /// <summary>Wahr, wenn ab (Zeile, Spalte) ein Suchmuster steht: Ring dunkel, Ring hell, 3 × 3 dunkel.</summary>
    private static bool IsFinder(bool[,] modules, int top, int left)
    {
        for (var row = 0; row < 7; row++)
        {
            for (var column = 0; column < 7; column++)
            {
                var ring = Math.Max(Math.Abs(row - 3), Math.Abs(column - 3));
                var dark = ring != 2;
                if (modules[top + row, left + column] != dark)
                {
                    return false;
                }
            }
        }

        return true;
    }

    [Fact]
    public void Kurze_Seriennummer_ergibt_Version_1_mit_drei_Suchmustern()
    {
        var code = QrCodeMatrix.Create("SN-000123");

        code.Version.Should().Be(1);
        code.Size.Should().Be(21);
        IsFinder(code.Modules, 0, 0).Should().BeTrue();
        IsFinder(code.Modules, 0, 14).Should().BeTrue();
        IsFinder(code.Modules, 14, 0).Should().BeTrue();
        IsFinder(code.Modules, 14, 14).Should().BeFalse("unten rechts steht kein Suchmuster");

        // Taktmuster in Zeile 6 zwischen den Suchmustern: abwechselnd dunkel und hell.
        for (var column = 8; column <= 12; column++)
        {
            code.Modules[6, column].Should().Be(column % 2 == 0);
        }
    }

    [Fact]
    public void Matrix_ist_nicht_leer()
    {
        var code = QrCodeMatrix.Create("ART-4711");
        var dark = code.Modules.Cast<bool>().Count(module => module);

        dark.Should().BeInRange(code.Size * code.Size * 3 / 10, code.Size * code.Size * 7 / 10);
    }

    [Fact]
    public void Version_waechst_mit_dem_Inhalt_bis_500_Zeichen_auch_mit_Umlauten()
    {
        var shortCode = QrCodeMatrix.Create(new string('7', 10));
        var longCode = QrCodeMatrix.Create(new string('7', 500));
        var umlauts = QrCodeMatrix.Create(new string('ä', 500));

        longCode.Version.Should().BeGreaterThan(shortCode.Version);
        umlauts.Version.Should().BeGreaterThan(longCode.Version, "ä braucht in UTF-8 zwei Bytes");
        umlauts.Version.Should().BeLessThanOrEqualTo(QrCodeMatrix.MaxVersion);
        umlauts.Size.Should().Be(21 + (4 * (umlauts.Version - 1)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("A\x0007B")]
    public void Unzulaessiger_Inhalt_fuehrt_zu_PrintDocumentException(string text)
    {
        var act = () => QrCodeMatrix.Create(text);

        act.Should().Throw<PrintDocumentException>();
    }

    [Fact]
    public void Hoechstens_500_Zeichen_und_keine_halben_Zeichenpaare()
    {
        var tooLong = () => QrCodeMatrix.Create(new string('a', 501));
        var halfPair = () => QrCodeMatrix.Create("A" + '\xD83D' + "B");

        tooLong.Should().Throw<PrintDocumentException>().WithMessage("*501 Zeichen*höchstens 500*");
        halfPair.Should().Throw<PrintDocumentException>().WithMessage("*unvollständiges Zeichen*");
        QrCodeMatrix.Create("Zeile 1\nZeile 2\tEnde").Version.Should().BeGreaterThan(0);
    }
}
