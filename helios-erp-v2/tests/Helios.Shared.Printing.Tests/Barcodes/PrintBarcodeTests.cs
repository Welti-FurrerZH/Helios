using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Barcodes;
using Helios.Shared.Printing.Fonts;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraImage = MigraDoc.DocumentObjectModel.Shapes.Image;

namespace Helios.Shared.Printing.Tests.Barcodes;

/// <summary>Baustein <see cref="PrintBarcode"/>: Prüfung, Lage im Fluss und das Bild im PDF.</summary>
public sealed class PrintBarcodeTests
{
    /// <summary>Etikette 100 × 50 mm mit 3 mm Rand, ohne Briefkopf (Satzspiegel 94 × 44 mm).</summary>
    private static readonly PrintPageSetup Label = new(100, 50, 3, 3, 3, 3, "Arial", 9);

    private static PrintDocument OnLabel(params PrintBlock[] blocks) => PrintTestKit.Document(blocks) with { Page = Label };

    private static Action Check(PrintDocument document) => () => PrintDocumentChecker.Check(document);

    [Fact]
    public void Gueltige_Codes_bestehen_die_Pruefung()
    {
        Check(OnLabel(
            new PrintBarcode("LAG-01-02-03", PrintBarcodeSymbology.Code128, 94, 20, ShowText: true),
            new PrintBarcode("SN-000123", PrintBarcodeSymbology.QrCode, 94, 44))).Should().NotThrow();
    }

    [Theory]
    [InlineData("", PrintBarcodeSymbology.Code128, "*keinen Text*")]
    [InlineData("Fach Zürich", PrintBarcodeSymbology.Code128, "*«ü»*Code 128*")]
    [InlineData("A\tB", PrintBarcodeSymbology.Code128, "*U+0009*")]
    [InlineData("A\x0001B", PrintBarcodeSymbology.QrCode, "*Steuerzeichen (U+0001)*")]
    [InlineData("SN-1", (PrintBarcodeSymbology)9, "*Art des Strichcodes ist unbekannt (9)*")]
    public void Unzulaessiger_Text_wird_mit_Meldung_abgelehnt(string text, PrintBarcodeSymbology symbology, string message)
    {
        Check(OnLabel(new PrintBarcode(text, symbology, 40, 20)))
            .Should().Throw<PrintDocumentException>().WithMessage(message);
        PrintBarcodeRules.IsValidText(text, symbology).Should().BeFalse();
    }

    [Fact]
    public void Laengen_nach_Art_des_Codes()
    {
        PrintBarcodeRules.IsValidText(new string('A', 80), PrintBarcodeSymbology.Code128).Should().BeTrue();
        PrintBarcodeRules.IsValidText(new string('A', 81), PrintBarcodeSymbology.Code128).Should().BeFalse();
        PrintBarcodeRules.IsValidText(new string('ö', 500), PrintBarcodeSymbology.QrCode).Should().BeTrue();
        PrintBarcodeRules.TextProblem(new string('ö', 501), PrintBarcodeSymbology.QrCode).Should().Contain("501 Zeichen");
    }

    /// <summary>Text mit genau so vielen Bytes in UTF-8, höchstens 500 Zeichen: «a» (1 Byte) und «€» (3 Bytes).</summary>
    private static string Utf8Text(int bytes)
    {
        var euros = Math.Max(0, (bytes - 500 + 1) / 2);
        return new string('€', euros) + new string('a', bytes - (3 * euros));
    }

    [Fact]
    public void Zu_schmale_Module_werden_mit_Meldung_abgelehnt()
    {
        // 80 Zeichen auf 94 mm: 11 × 82 + 13 + 20 = 935 Module zu je 0.10 mm; lesbar ab 0.19 mm.
        var longest = new string('A', 80);
        PrintBarcodeRules.ModuleWidthMm(longest, PrintBarcodeSymbology.Code128, 94, 39).Should().BeApproximately(94d / 935, 1e-9);
        Check(OnLabel(new PrintBarcode(longest, PrintBarcodeSymbology.Code128, 94, 39, ShowText: true)))
            .Should().Throw<PrintDocumentException>().WithMessage("*94 mm Breite zu lang*0.10 mm schmal*ab 0.19 mm*mindestens 177.7 mm Breite*");

        // 39 Zeichen passen auf 94 mm (484 Module, 0.194 mm), 40 nicht mehr (495 Module, 0.190 mm knapp darunter).
        PrintBarcodeRules.ModuleProblem(new string('A', 39), PrintBarcodeSymbology.Code128, 94, 39).Should().BeNull();
        PrintBarcodeRules.ModuleProblem(new string('A', 40), PrintBarcodeSymbology.Code128, 94, 39).Should().Contain("kürzerer Text");

        // QR: 500 × «€» sind 1'500 Bytes, Version 32 mit 145 + 8 Modulen je Seite; auf 25 mm wären es 0.16 mm.
        var full = new string('€', 500);
        Check(OnLabel(new PrintBarcode(full, PrintBarcodeSymbology.QrCode, 60, 25)))
            .Should().Throw<PrintDocumentException>().WithMessage("*QR-Code*25 mm Seitenlänge*0.16 mm klein*mindestens 29.1 mm Seitenlänge*");
        Check(OnLabel(new PrintBarcode(full, PrintBarcodeSymbology.QrCode, 30, 30))).Should().NotThrow();

        // Ungültiger Text oder ungültige Fläche: keine Modulbreite; das melden die Prüfungen von Text und Fläche.
        PrintBarcodeRules.ModuleWidthMm("Zürich", PrintBarcodeSymbology.Code128, 94, 39).Should().BeNull();
        PrintBarcodeRules.ModuleWidthMm("SN-1", PrintBarcodeSymbology.QrCode, 40, 0).Should().BeNull();
        PrintBarcodeRules.ModuleWidthMm("SN-1", PrintBarcodeSymbology.Code128, double.NaN, 10).Should().BeNull();
        PrintBarcodeRules.ModuleProblem("", PrintBarcodeSymbology.QrCode, 1, 1).Should().BeNull();
    }

    [Fact]
    public void Modulbreite_der_Regeln_stimmt_mit_dem_gezeichneten_Code_ueberein()
    {
        foreach (var text in new[] { "L", "LAG-01-02-03", new string('~', 80) })
        {
            var modules = Code128.Modules(text).Sum() + (2 * BarcodeDrawing.Code128QuietModules);
            PrintBarcodeRules.ModuleWidthMm(text, PrintBarcodeSymbology.Code128, modules, 10).Should().BeApproximately(1, 1e-9, text);
        }

        // QR an jeder Grenze der Versionen 1 bis 32 (mehr Bytes fassen 500 Zeichen nicht), dazu Ziffern, Umlaute und Zeichenpaare.
        int[] capacities = [14, 26, 42, 62, 84, 106, 122, 152, 180, 213, 251, 287, 331, 362, 412, 450, 504, 560, 624, 666, 711, 779, 857, 911, 997, 1059, 1125, 1190, 1264, 1370, 1452];
        var texts = capacities.SelectMany(capacity => new[] { Utf8Text(capacity), Utf8Text(capacity + 1) })
            .Concat(["12345678901234567890", "SN-000123", "Grösse 😀 Zürich\nZeile 2", "😀😀" + new string('ä', 300)]);
        foreach (var text in texts)
        {
            var code = QrCodeMatrix.Create(text);
            var modules = code.Size + (2 * BarcodeDrawing.QrQuietModules);
            PrintBarcodeRules.ModuleWidthMm(text, PrintBarcodeSymbology.QrCode, modules, modules + 5)
                .Should().BeApproximately(1, 1e-9, $"{System.Text.Encoding.UTF8.GetByteCount(text)} Bytes, Version {code.Version}");
        }
    }

    [Fact]
    public void Klartext_wird_eine_Zeile_und_auf_die_Breite_gekuerzt()
    {
        using var measurer = new PrintTextMeasurer(PrintFontCatalog.Shared.ResolveFamily(null));

        BarcodeCaption.Line("LAG-01-02-03", measurer, 94).Should().Be("LAG-01-02-03");
        BarcodeCaption.Line(" Zeile 1\r\nZeile 2\tEnde ", measurer, 94).Should().Be("Zeile 1 Zeile 2 Ende");

        var line = BarcodeCaption.Line(new string('W', 80), measurer, 40);
        line.Should().MatchRegex("^W+…$");
        measurer.WidthMm(line, PrintBarcodeRules.TextSizePt).Should().BeLessThanOrEqualTo(40 - 0.3);
        measurer.WidthMm("W" + line, PrintBarcodeRules.TextSizePt).Should().BeGreaterThan(40 - 0.3, "so viel Text, wie Platz hat");

        var pairs = BarcodeCaption.Line(string.Concat(Enumerable.Repeat("a😀", 60)), measurer, 20);
        pairs.Where((character, index) => char.IsHighSurrogate(character) && (index + 1 >= pairs.Length || !char.IsLowSurrogate(pairs[index + 1])))
            .Should().BeEmpty("ein Zeichenpaar wird nie geteilt");
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-5, 20)]
    [InlineData(40, 0)]
    [InlineData(double.NaN, 20)]
    [InlineData(94.5, 20)]
    [InlineData(40, 44.5)]
    public void Flaeche_muss_groesser_als_0_und_hoechstens_der_Satzspiegel_sein(double width, double height)
    {
        Check(OnLabel(new PrintBarcode("LAG-1", PrintBarcodeSymbology.Code128, width, height)))
            .Should().Throw<PrintDocumentException>().WithMessage("*ungültig*");
        Check(OnLabel(new PrintBarcode("LAG-1", PrintBarcodeSymbology.QrCode, width, height)))
            .Should().Throw<PrintDocumentException>().WithMessage("*QR-Codes*ungültig*");
    }

    [Fact]
    public void Klartext_braucht_Platz_unter_dem_Code()
    {
        Check(OnLabel(new PrintBarcode("LAG-1", PrintBarcodeSymbology.Code128, 94, 44))).Should().NotThrow();
        Check(OnLabel(new PrintBarcode("LAG-1", PrintBarcodeSymbology.Code128, 94, 44, ShowText: true)))
            .Should().Throw<PrintDocumentException>().WithMessage("*Klartext*");

        // QR: massgebend ist die kleinere Seite.
        Check(OnLabel(new PrintBarcode("SN-1", PrintBarcodeSymbology.QrCode, 30, 44, ShowText: true))).Should().NotThrow();
    }

    [Theory]
    [InlineData("WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW", PrintBarcodeSymbology.Code128, 94, null)]
    [InlineData("Zeile 1\nZeile 2\r\nZeile 3\tZeile 4", PrintBarcodeSymbology.QrCode, 39, "Zeile 1 Zeile 2 Zeile 3 Zeile 4")]
    public async Task Klartext_steht_in_einer_Zeile_gekuerzt_und_bleibt_auf_der_Etikette(string text, PrintBarcodeSymbology symbology, double widthMm, string? expected)
    {
        // Etikette 100 × 50 mm, Rand 3 mm: Code 39 mm hoch, darunter bleiben 5 mm für eine Zeile Klartext.
        var document = OnLabel(new PrintBarcode(text, symbology, widthMm, 39, ShowText: true));
        Check(document).Should().NotThrow();

        var prepared = PrintTestKit.Renderer.Prepare(document);
        var table = PrintTestKit.FindTable(prepared.Document, PrintTags.FlowImage);
        var caption = PrintTestKit.Walk(table).OfType<Paragraph>().Last();
        PrintTestKit.Walk(caption).OfType<Character>().Count().Should().Be(0, "kein Zeilenumbruch und kein Tabulator im Klartext");
        var line = string.Concat(PrintTestKit.Walk(caption).OfType<Text>().Select(part => part.Content));
        if (expected is null)
        {
            line.Should().EndWith("…", "zu langer Klartext wird gekürzt");
        }
        else
        {
            line.Should().Be(expected, "Zeilenumbrüche und Tabulatoren werden Leerzeichen");
        }

        using (var measurer = new PrintTextMeasurer(prepared.FontName))
        {
            measurer.WidthMm(line, PrintBarcodeRules.TextSizePt).Should().BeLessThan(widthMm);
        }

        var info = prepared.Renderer.GetRenderInfoFromPage(1)!.Single(item => item.DocumentObject is Table { Tag: PrintTags.FlowImage });
        var area = info.LayoutInfo.ContentArea;
        (area.Y.Millimeter + area.Height.Millimeter).Should().BeLessThanOrEqualTo(50 - 3 + 0.01, "nichts ragt in den unteren Rand");

        var pdf = await PrintTestKit.RenderAsync(document);
        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain(PdfProbe.Compact(line));
    }

    [Fact]
    public void Zu_niedrige_Seite_wegen_der_Fusszeile_wird_beim_Aufbau_abgelehnt()
    {
        var document = OnLabel(new PrintBarcode("LAG-1", PrintBarcodeSymbology.Code128, 90, 42)) with
        {
            Letterhead = new PrintLetterhead { ShowPageNumbers = true },
        };

        var act = () => PrintTestKit.Renderer.Prepare(document);

        act.Should().Throw<PrintDocumentException>().WithMessage("*zu niedrig für einen Strichcode*");
    }

    [Fact]
    public void Code128_steht_als_ungeglaettetes_Bild_in_der_verlangten_Groesse_im_Fluss()
    {
        // Lagerplatz-Etikette 200 × 65 mm, Code 169 × 31 mm wie die Vorlage des Originals.
        var page = new PrintPageSetup(200, 65, 5, 15.5, 5, 15.5, "Arial", 10);
        var prepared = PrintTestKit.Renderer.Prepare(PrintTestKit.Document(
            new PrintBarcode("LAG-01-02-03", PrintBarcodeSymbology.Code128, 169, 31, ShowText: true, PrintAlignment.Center)) with { Page = page });

        var table = PrintTestKit.FindTable(prepared.Document, PrintTags.FlowImage);
        table.Rows.Alignment.Should().Be(RowAlignment.Center);
        var image = PrintTestKit.Walk(table).OfType<MigraImage>().Single();
        image.Width.Millimeter.Should().BeApproximately(169, 0.01);
        image.Height.Millimeter.Should().BeApproximately(31, 0.01);
        image.Interpolate.Should().BeFalse();
        PrintTestKit.Walk(table).OfType<Paragraph>().Should().HaveCount(2, "Bild und Klartext stehen in derselben Zeile");
        prepared.PageCount.Should().Be(1);
    }

    [Fact]
    public void QR_ist_ein_Quadrat_mit_der_kleineren_Seite_rechts_ausgerichtet()
    {
        var prepared = PrintTestKit.Renderer.Prepare(PrintTestKit.Document(
            new PrintBarcode("SN-000123", PrintBarcodeSymbology.QrCode, 60, 35, Alignment: PrintAlignment.Right)));

        var table = PrintTestKit.FindTable(prepared.Document, PrintTags.FlowImage);
        table.Rows.Alignment.Should().Be(RowAlignment.Right);
        table.Columns[0].Width.Millimeter.Should().BeApproximately(35, 0.01);
        var image = PrintTestKit.Walk(table).OfType<MigraImage>().Single();
        image.Width.Millimeter.Should().BeApproximately(35, 0.01);
        image.Height.Millimeter.Should().BeApproximately(35, 0.01);
    }

    [Fact]
    public async Task Code128_im_PDF_gibt_genau_die_Module_wieder()
    {
        const string text = "LAG-01-02-03";
        var pdf = await PrintTestKit.RenderAsync(OnLabel(new PrintBarcode(text, PrintBarcodeSymbology.Code128, 94, 20, ShowText: true)));

        using var probe = PrintTestKit.Open(pdf);
        var image = PdfImageReader.Images(probe, 1).Should().ContainSingle().Which;
        image.Interpolate.Should().BeFalse();
        image.Height.Should().Be(1);

        // Läufe gleicher Helligkeit: Ruhezone, dann Striche und Lücken, dann Ruhezone.
        var runs = new List<(bool Dark, int Length)>();
        for (var x = 0; x < image.Width; x++)
        {
            var dark = image.IsDark(x, 0);
            if (runs.Count > 0 && runs[^1].Dark == dark)
            {
                runs[^1] = (dark, runs[^1].Length + 1);
            }
            else
            {
                runs.Add((dark, 1));
            }
        }

        runs[0].Dark.Should().BeFalse();
        runs[^1].Dark.Should().BeFalse();
        var modules = Code128.Modules(text);
        var perModule = runs[0].Length / BarcodeDrawing.Code128QuietModules;
        runs.Skip(1).SkipLast(1).Select(run => run.Length / perModule).Should().Equal(modules);
        runs.Skip(1).SkipLast(1).Should().OnlyContain(run => run.Length % perModule == 0);
        probe.AllText().Should().Contain(text);
    }

    [Fact]
    public async Task QR_im_PDF_gibt_genau_die_Matrix_wieder()
    {
        const string text = "SN-000123";
        var pdf = await PrintTestKit.RenderAsync(OnLabel(new PrintBarcode(text, PrintBarcodeSymbology.QrCode, 40, 40)));

        using var probe = PrintTestKit.Open(pdf);
        var image = PdfImageReader.Images(probe, 1).Should().ContainSingle().Which;
        var code = QrCodeMatrix.Create(text);
        var total = code.Size + (2 * BarcodeDrawing.QrQuietModules);
        image.Width.Should().Be(image.Height);
        (image.Width % total).Should().Be(0);
        var perModule = image.Width / total;

        for (var row = 0; row < total; row++)
        {
            for (var column = 0; column < total; column++)
            {
                var inside = row >= 4 && row < total - 4 && column >= 4 && column < total - 4;
                var expected = inside && code.Modules[row - 4, column - 4];
                image.IsDark((column * perModule) + (perModule / 2), (row * perModule) + (perModule / 2))
                    .Should().Be(expected, $"Modul {row}/{column}");
            }
        }
    }

    [Fact]
    public async Task Hundert_Etiketten_je_eine_Seite()
    {
        var blocks = new List<PrintBlock>();
        for (var index = 1; index <= 100; index++)
        {
            if (index > 1)
            {
                blocks.Add(new PrintPageBreak());
            }

            blocks.Add(new PrintBarcode($"SN-{index:000000}", PrintBarcodeSymbology.QrCode, 25, 25, ShowText: true));
            blocks.Add(new PrintHeading($"SN-{index:000000}", 2));
        }

        var pdf = await PrintTestKit.RenderAsync(OnLabel([.. blocks]));

        pdf.PageCount.Should().Be(100);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(100).Should().Contain("SN-000100");
        PdfImageReader.Images(probe, 100).Should().ContainSingle();
    }
}
