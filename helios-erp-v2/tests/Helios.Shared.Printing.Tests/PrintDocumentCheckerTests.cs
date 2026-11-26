using FluentAssertions;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Tests;

/// <summary>Masse und Grenzen gegen Missbrauch (Regel 8 der Druckgrundlage).</summary>
public sealed class PrintDocumentCheckerTests
{
    private static readonly PrintTableColumn[] OneColumn = [new PrintTableColumn("Text", 0)];

    private static PrintTable Rows(int count) =>
        new(OneColumn, Enumerable.Range(0, count).Select(index => new PrintTableRow([index.ToString(System.Globalization.CultureInfo.InvariantCulture)])).ToList());

    private static Action Check(PrintDocument document) => () => PrintDocumentChecker.Check(document);

    [Fact]
    public void Genau_5000_Tabellenzeilen_sind_erlaubt_auch_mit_Adresse_Infozeilen_und_Liste()
    {
        var document = PrintTestKit.Document(Rows(2500), new PrintKeyValues([new("Stand", "heute")]), Rows(2500)) with
        {
            Address = new PrintAddressBlock(["A", "B", "C"]),
            Info = [new PrintInfoLine("Datum", "25.11.2026")],
        };

        Check(document).Should().NotThrow();
    }

    [Fact]
    public void Mehr_als_5000_Tabellenzeilen_fuehren_zu_PrintDocumentException()
    {
        Check(PrintTestKit.Document(Rows(5001))).Should().Throw<PrintDocumentException>().WithMessage("*5'000 Tabellenzeilen*");
        Check(PrintTestKit.Document(Rows(2500), Rows(2501))).Should().Throw<PrintDocumentException>();
    }

    [Fact]
    public void Listen_aus_Bezeichnung_und_Wert_haben_dieselbe_Grenze_fuer_sich()
    {
        var lines = Enumerable.Range(0, 2501).Select(_ => new PrintInfoLine("a", "b")).ToList();
        var half = lines.Take(2500).ToList();

        Check(PrintTestKit.Document(new PrintKeyValues(half), new PrintKeyValues(half))).Should().NotThrow();
        Check(PrintTestKit.Document(new PrintKeyValues(half), new PrintKeyValues(lines)))
            .Should().Throw<PrintDocumentException>().WithMessage("*Listen aus Bezeichnung und Wert*");
    }

    [Fact]
    public async Task Grenze_gilt_auch_beim_Erzeugen_des_PDF()
    {
        var act = () => PrintTestKit.RenderAsync(PrintTestKit.Document(Rows(5001)));

        await act.Should().ThrowAsync<PrintDocumentException>();
    }

    [Fact]
    public void Hoechstens_2000_Bausteine()
    {
        Check(PrintTestKit.Document(Enumerable.Repeat<PrintBlock>(new PrintSpacer(0), 2000).ToArray())).Should().NotThrow();
        Check(PrintTestKit.Document(Enumerable.Repeat<PrintBlock>(new PrintSpacer(0), 2001).ToArray()))
            .Should().Throw<PrintDocumentException>().WithMessage("*2'001 Bausteine*2'000*");
    }

    [Fact]
    public void Formatierter_Text_hoechstens_1_MB()
    {
        const int limit = 1024 * 1024;
        var exactly = "<p>" + new string('a', limit - 7) + "</p>";
        exactly.Length.Should().Be(limit);

        Check(PrintTestKit.Document(new PrintRichText(exactly))).Should().NotThrow();
        Check(PrintTestKit.Document(new PrintRichText(exactly + "b")))
            .Should().Throw<PrintDocumentException>().WithMessage("Ein formatierter Text ist grösser als 1 MB.");

        // Gezählt werden Bytes (UTF-8): ein Umlaut zählt doppelt.
        var umlauts = "<p>" + new string('ä', (limit / 2) + 1) + "</p>";
        umlauts.Length.Should().BeLessThan(limit);
        Check(PrintTestKit.Document(new PrintRichText(umlauts))).Should().Throw<PrintDocumentException>();
    }

    [Fact]
    public void Kopftext_und_Fusstext_hoechstens_1_MB()
    {
        var large = "<p>" + new string('x', 1024 * 1024) + "</p>";

        Check(new PrintDocument { Title = "K", Letterhead = new PrintLetterhead { HeaderRichText = large } })
            .Should().Throw<PrintDocumentException>().WithMessage("Der Kopftext*");
        Check(new PrintDocument { Title = "F", Letterhead = new PrintLetterhead { FooterRichText = large } })
            .Should().Throw<PrintDocumentException>().WithMessage("Der Fusstext*");
    }

    [Fact]
    public void Adresse_und_Infozeilen_haben_eine_eigene_Grenze()
    {
        var lines = Enumerable.Range(0, 101).Select(index => "Zeile " + index).ToList();

        Check(new PrintDocument { Title = "A", Address = new PrintAddressBlock(lines) }).Should().Throw<PrintDocumentException>().WithMessage("Die Adresse*");
        Check(new PrintDocument { Title = "I", Info = lines.Select(line => new PrintInfoLine(line, line)).ToList() }).Should().Throw<PrintDocumentException>();
    }

    public static TheoryData<string, PrintPageSetup> InvalidPages()
    {
        var a4 = PrintPageSetup.A4Portrait;
        return new TheoryData<string, PrintPageSetup>
        {
            { "Breite 0", a4 with { WidthMm = 0 } },
            { "Höhe negativ", a4 with { HeightMm = -297 } },
            { "Breite keine Zahl", a4 with { WidthMm = double.NaN } },
            { "Höhe unendlich", a4 with { HeightMm = double.PositiveInfinity } },
            { "Rand negativ", a4 with { MarginLeftMm = -1 } },
            { "Ränder breiter als die Seite", a4 with { MarginLeftMm = 100, MarginRightMm = 100 } },
            { "Ränder höher als die Seite", a4 with { MarginTopMm = 150, MarginBottomMm = 140 } },
            { "Schrift 0 Punkt", a4 with { FontSizePt = 0 } },
            { "Schrift 500 Punkt", a4 with { FontSizePt = 500 } },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidPages))]
    public async Task Ungueltige_Masse_fuehren_zu_PrintDocumentException(string name, PrintPageSetup page)
    {
        var act = () => PrintTestKit.RenderAsync(new PrintDocument { Title = name, Page = page });

        (await act.Should().ThrowAsync<PrintDocumentException>(name)).Which.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Ungueltige_Masse_von_Bausteinen_und_Logo()
    {
        Check(PrintTestKit.Document(new PrintSpacer(-1))).Should().Throw<PrintDocumentException>().WithMessage("Die Höhe eines Abstands*");
        Check(PrintTestKit.Document(new PrintSpacer(double.NaN))).Should().Throw<PrintDocumentException>();
        Check(PrintTestKit.Document(new PrintTable([new PrintTableColumn("A", -5)], []))).Should().Throw<PrintDocumentException>();
        Check(new PrintDocument
        {
            Title = "Logo",
            Letterhead = new PrintLetterhead { Logo = new PrintImage(TestImages.Png(4, 4, 0, 0, 0), "image/png"), LogoWidthMm = 0 },
        }).Should().Throw<PrintDocumentException>().WithMessage("Die Breite des Logos*");
    }

    [Fact]
    public void Inhalt_von_Texten_wird_nicht_beurteilt()
    {
        var document = new PrintDocument
        {
            Title = string.Empty,
            Language = "xx",
            Address = new PrintAddressBlock(["<script>", "", "\0"]),
            Info = [new PrintInfoLine("", "")],
            Blocks = [new PrintHeading("<p>"), new PrintRichText("<script>alert(1)</script><b>x</b>"), new PrintTable(OneColumn, [new PrintTableRow(["]]>"])])],
        };

        Check(document).Should().NotThrow();
    }
}
