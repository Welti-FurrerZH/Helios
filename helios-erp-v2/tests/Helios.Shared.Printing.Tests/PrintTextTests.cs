using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Fonts;
using MigraDoc.DocumentObjectModel;

namespace Helios.Shared.Printing.Tests;

/// <summary>Reiner Text im PDF: bereinigen und überlange Wörter umbrechen.</summary>
public sealed class PrintTextTests : IDisposable
{
    private readonly PrintTextMeasurer _measurer;

    public PrintTextTests()
    {
        PrintFontCatalog.Install();
        _measurer = new PrintTextMeasurer(PrintFontCatalog.Shared.ResolveFamily(null));
    }

    public void Dispose() => _measurer.Dispose();

    [Fact]
    public void Clean_entfernt_Steuerzeichen_und_einzelne_Haelften_von_Zeichenpaaren()
    {
        PrintText.Clean(null).Should().BeEmpty();
        PrintText.Clean("a\r\nb\rc\vd").Should().Be("a\nb\nc\nd");
        PrintText.Clean("Ä" + (char)0xD83D + "Ö" + (char)0xDE00).Should().Be("ÄÖ");
        PrintText.Clean("Smiley " + char.ConvertFromUtf32(0x1F600)).Should().Be("Smiley " + char.ConvertFromUtf32(0x1F600));
        PrintText.Clean("a" + (char)0x2003 + "b" + (char)0x202F + "c").Should().Be("a b" + (char)0x00A0 + "c");
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x07)]
    [InlineData(0x1B)]
    [InlineData(0x7F)]
    [InlineData(0x85)]
    [InlineData(0x200B)]
    [InlineData(0x200E)]
    [InlineData(0x202E)]
    [InlineData(0x2060)]
    [InlineData(0xFEFF)]
    public void Clean_laesst_unsichtbare_Steuer_und_Formatzeichen_weg(int code)
    {
        PrintText.Clean("x" + (char)code + "y").Should().Be("xy", $"U+{code:X4}");
    }

    [Fact]
    public void Woerter_die_passen_bleiben_unveraendert()
    {
        const string text = "Ein ganz gewöhnlicher Satz mit Wörtern, Zahlen 1'250.00 und «Zeichen».";

        PrintText.BreakLongWords(text, new TextFit(_measurer, 60, 10)).Should().BeSameAs(text);
    }

    [Theory]
    [InlineData(20, 10, false)]
    [InlineData(8, 9, true)]
    [InlineData(45, 12, true)]
    public void Ueberlange_Woerter_werden_auf_die_Breite_umbrochen(double widthMm, double sizePt, bool bold)
    {
        var word = string.Concat(Enumerable.Repeat("WMmwÄ@", 12));

        var result = PrintText.BreakLongWords("vor " + word + " nach", new TextFit(_measurer, widthMm, sizePt, bold));

        result.Replace("\n", string.Empty, StringComparison.Ordinal).Should().Be("vor " + word + " nach");
        var pieces = result.Split('\n');
        pieces.Should().HaveCountGreaterThan(2);
        foreach (var piece in pieces)
        {
            foreach (var part in piece.Split(' '))
            {
                _measurer.WidthMm(part, sizePt, bold).Should().BeLessThanOrEqualTo(widthMm, $"«{part}» passt in {widthMm} mm");
            }
        }
    }

    [Fact]
    public void Umbruch_lieber_hinter_einem_Bindestrich()
    {
        var result = PrintText.BreakLongWords("LU-2040-WÄRMETAUSCHER", new TextFit(_measurer, 35, 9));

        result.Should().Be("LU-2040-\nWÄRMETAUSCHER");
    }

    [Fact]
    public void Zeichenpaare_werden_nicht_getrennt()
    {
        var emoji = char.ConvertFromUtf32(0x1F600);
        var text = string.Concat(Enumerable.Repeat(emoji, 40));

        var result = PrintText.BreakLongWords(text, new TextFit(_measurer, 10, 10));

        foreach (var piece in result.Split('\n'))
        {
            piece.Length.Should().BeGreaterThan(0);
            char.IsHighSurrogate(piece[0]).Should().BeTrue();
            char.IsLowSurrogate(piece[^1]).Should().BeTrue();
        }
    }

    [Fact]
    public async Task Lange_Artikelnummer_und_Adresse_bleiben_in_ihrer_Spalte()
    {
        const string article = "LU-2040-EC-1200-F7M5-RECHTS";
        const string url = "https://www.helios-muster.example/datenblaetter/lueftung/lu-2040-ec-1200.pdf?ausgabe=2026-11-25&sprache=de";
        var document = PrintTestKit.Document(new PrintTable(
            [new PrintTableColumn("Art.-Nr.", 20), new PrintTableColumn("Bezeichnung", 0), new PrintTableColumn("Betrag", 25, PrintAlignment.Right)],
            [new PrintTableRow([article, "Datenblatt " + url, "1'250.00"])]));

        var prepared = PrintTestKit.Renderer.Prepare(document);
        var row = PrintTestKit.FindTable(prepared.Document, PrintTags.Table + ":1").Rows[1];
        LineBreaks(row.Cells[0]).Should().BeGreaterThan(0, "die Artikelnummer ist breiter als 20 mm");
        LineBreaks(row.Cells[1]).Should().BeGreaterThan(0, "die Adresse ist breiter als die Spalte");
        LineBreaks(row.Cells[2]).Should().Be(0, "ein Betrag passt");
        PrintTestKit.Walk(row.Cells[0]).OfType<Text>().First().Content.Should().EndWith("-", "umbrochen wird hinter einem Bindestrich");

        var pdf = await PrintTestKit.RenderAsync(document);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain(article).And.Contain(url);
    }

    private static int LineBreaks(DocumentObject cell) =>
        PrintTestKit.Walk(cell).OfType<Character>().Count(character => character.SymbolName == SymbolName.LineBreak);
}
