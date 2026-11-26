using System.Text;
using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;
using Helios.Shared.Printing.Fonts;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Fields;
using MigraDoc.DocumentObjectModel.Tables;

namespace Helios.Shared.Printing.Tests;

public sealed class MigraDocPdfRendererTests
{
    private static readonly PrintTableColumn[] TwoColumns =
    [
        new PrintTableColumn("Bezeichnung", 0),
        new PrintTableColumn("Betrag", 30, PrintAlignment.Right),
    ];

    // ---- Grundlagen: PDF, Seitenzahl, Metadaten ----

    [Fact]
    public async Task Leeres_Dokument_ergibt_ein_gueltiges_PDF_mit_einer_Seite()
    {
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument { Title = "Leer" });

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        probe.Document.Info.Title.Should().Be("Leer");
        probe.Document.Language.Should().Be("de");
    }

    [Fact]
    public async Task Dokument_nur_aus_leeren_Bausteinen_ergibt_eine_Seite()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintTestKit.Document(
            new PrintHeading("  "),
            new PrintRichText("<p></p>"),
            new PrintKeyValues([]),
            new PrintTable([], []),
            new PrintPageBreak(),
            new PrintSpacer(0)));

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
    }

    [Theory]
    [InlineData("de", "de", "Seite 1 von 1")]
    [InlineData("fr", "fr", "Page 1 sur 1")]
    [InlineData("it", "it", "Pagina 1 di 1")]
    [InlineData("en", "en", "Page 1 of 1")]
    [InlineData("fr-CH", "fr", "Page 1 sur 1")]
    [InlineData("", "de", "Seite 1 von 1")]
    public async Task Titel_Sprache_und_Seitenzahl_in_der_Sprache_des_Dokuments(string language, string expectedLanguage, string pageLabel)
    {
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Offerte OF-1 «Seeblick»",
            Language = language,
            Letterhead = PrintTestKit.PageNumbersOnly,
            Blocks = [new PrintHeading("Betreff")],
        });

        using var probe = PrintTestKit.Open(pdf);
        probe.Document.Info.Title.Should().Be("Offerte OF-1 «Seeblick»");
        probe.Document.Language.Should().Be(expectedLanguage);
        probe.Document.Info.Creator.Should().Be("Helios ERP");
        probe.Document.Info.Author.Should().Be("Helios ERP");
        probe.PageText(1).Should().Contain(PdfProbe.Compact(pageLabel));
    }

    [Fact]
    public async Task Pdf_enthaelt_keinen_Benutzernamen()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintSamples.Offer());

        var user = Environment.UserName;
        if (user.Length >= 4)
        {
            Encoding.Latin1.GetString(pdf.Content).Should().NotContain(user);
        }
    }

    [Fact]
    public async Task Abgebrochener_Druck_wirft_OperationCanceledException()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var act = () => PrintTestKit.Renderer.RenderAsync(PrintSamples.Offer(), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // ---- Bausteine ----

    [Fact]
    public async Task Alle_Bausteine_erscheinen_in_ihrer_Reihenfolge()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintTestKit.Document(
            new PrintHeading("Titel Eins"),
            new PrintHeading("Titel Zwei", 2),
            new PrintHeading("Titel Drei", 3),
            new PrintRichText("<p>Absatz Vier</p>"),
            new PrintKeyValues([new PrintInfoLine("Lieferfrist", "Fünf Wochen")]),
            new PrintSpacer(10),
            new PrintTable(TwoColumns, [new PrintTableRow(["Zelle Sechs", "6.00"])]),
            new PrintSignature("Freundliche Grüsse\nSieben AG")));

        using var probe = PrintTestKit.Open(pdf);
        var text = probe.AllText();
        string[] expected = ["TitelEins", "TitelZwei", "TitelDrei", "AbsatzVier", "LieferfristFünfWochen", "BezeichnungBetrag", "ZelleSechs6.00", "FreundlicheGrüsseSiebenAG"];
        var position = -1;
        foreach (var part in expected)
        {
            var found = text.IndexOf(part, StringComparison.Ordinal);
            found.Should().BeGreaterThan(position, $"«{part}» folgt auf den vorigen Baustein");
            position = found;
        }
    }

    [Fact]
    public void Ueberschriften_haben_ihre_Stufe()
    {
        var prepared = PrintTestKit.Renderer.Prepare(PrintTestKit.Document(
            new PrintHeading("Eins", 1),
            new PrintHeading("Zwei", 2),
            new PrintHeading("Drei", 3),
            new PrintHeading("Null", 0),
            new PrintHeading("Neun", 9)));

        var styles = prepared.Document.LastSection!.Elements.OfType<Paragraph>().Select(paragraph => paragraph.Style).ToList();
        styles.Should().Equal(PrintStyles.Heading1, PrintStyles.Heading2, PrintStyles.Heading3, PrintStyles.Heading1, PrintStyles.Heading3);
    }

    [Fact]
    public async Task Seitenumbruch_beginnt_eine_neue_Seite_ohne_leere_Blaetter()
    {
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Umbruch",
            Letterhead = PrintTestKit.PageNumbersOnly,
            Blocks =
            [
                new PrintPageBreak(),
                new PrintHeading("Erste Seite"),
                new PrintPageBreak(),
                new PrintPageBreak(),
                new PrintHeading("Zweite Seite"),
                new PrintPageBreak(),
            ],
        });

        pdf.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("ErsteSeite").And.Contain("Seite1von2").And.NotContain("ZweiteSeite");
        probe.PageText(2).Should().Contain("ZweiteSeite").And.Contain("Seite2von2");
    }

    [Fact]
    public async Task Fusstext_und_Seitenzahl_stehen_auf_jeder_Seite()
    {
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Fuss",
            Letterhead = new PrintLetterhead { FooterRichText = "<p>Fuss <strong>Zeile</strong></p>" },
            Blocks = [new PrintHeading("A"), new PrintPageBreak(), new PrintHeading("B"), new PrintPageBreak(), new PrintHeading("C")],
        });

        pdf.PageCount.Should().Be(3);
        using var probe = PrintTestKit.Open(pdf);
        for (var page = 1; page <= 3; page++)
        {
            probe.PageText(page).Should().Contain("FussZeile").And.Contain($"Seite{page}von3");
        }
    }

    [Fact]
    public async Task Ohne_Briefkopf_oder_ohne_Seitenzahl_steht_keine_Seitenzahl()
    {
        var withoutLetterhead = await PrintTestKit.RenderAsync(PrintTestKit.Document(new PrintHeading("Inhalt")));
        var withoutNumbers = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Ohne",
            Letterhead = new PrintLetterhead { ShowPageNumbers = false, FooterRichText = "<p>Nur Fuss</p>" },
            Blocks = [new PrintHeading("Inhalt")],
        });

        using (var probe = PrintTestKit.Open(withoutLetterhead))
        {
            probe.PageText(1).Should().NotContain("Seite1von1");
        }

        using (var probe = PrintTestKit.Open(withoutNumbers))
        {
            probe.PageText(1).Should().Contain("NurFuss").And.NotContain("Seite1von1");
        }
    }

    // ---- Tabellen ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Mehrseitige_Tabelle_wiederholt_den_Kopf_auf_Wunsch(bool repeatHeader)
    {
        var rows = Enumerable.Range(1, 160)
            .Select(index => new PrintTableRow([$"P{index:D4}x Beschreibung der Position", $"{index}.00"]))
            .ToList();
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Lange Tabelle",
            Letterhead = PrintTestKit.PageNumbersOnly,
            Blocks = [new PrintTable(TwoColumns, rows, repeatHeader)],
        });

        pdf.PageCount.Should().BeGreaterThan(2);
        using var probe = PrintTestKit.Open(pdf);
        for (var page = 1; page <= probe.PageCount; page++)
        {
            probe.CountOnPage(page, "BezeichnungBetrag").Should().Be(repeatHeader || page == 1 ? 1 : 0, $"Kopfzeile auf Seite {page}");
            probe.PageText(page).Should().Contain($"Seite{page}von{pdf.PageCount}");
        }

        // Jede Zeile genau einmal: nicht verloren, nicht verdoppelt, nicht getrennt.
        var all = probe.AllText();
        for (var index = 1; index <= 160; index++)
        {
            var token = $"P{index:D4}xBeschreibungderPosition{index}.00";
            all.IndexOf(token, StringComparison.Ordinal).Should().BeGreaterThanOrEqualTo(0, token);
            all.IndexOf(token, StringComparison.Ordinal).Should().Be(all.LastIndexOf(token, StringComparison.Ordinal), token);
        }
    }

    [Fact]
    public async Task Zeilenarten_haben_ihre_Linien_und_Schrift()
    {
        var document = PrintTestKit.Document(new PrintTable(
            TwoColumns,
            [
                new PrintTableRow(["Gruppe A"], PrintRowStyle.GroupHeader),
                new PrintTableRow(["Teil 1", "10.00"]),
                new PrintTableRow(["Teil 2", "20.00"]),
                new PrintTableRow(["Zwischensumme A", "30.00"], PrintRowStyle.Subtotal),
                new PrintTableRow(["Total", "30.00"], PrintRowStyle.Total),
            ]));

        var prepared = PrintTestKit.Renderer.Prepare(document);
        var table = PrintTestKit.FindTable(prepared.Document, PrintTags.Table + ":1");

        table.Rows.Count.Should().Be(7, "Kopf, Gruppe, zwei Zeilen, Zwischensumme, Total und die zweite Linie des Totals");
        var header = table.Rows[0];
        header.HeadingFormat.Should().BeTrue();
        header.Format.Font.Bold.Should().BeTrue();
        header.Borders.Bottom.Width.Point.Should().BeGreaterThan(0);

        var group = table.Rows[1];
        group.Format.Font.Bold.Should().BeTrue();
        group.Cells[0].MergeRight.Should().Be(1, "der Titel der Gruppe läuft über die ganze Breite");
        group.KeepWith.Should().BeGreaterThan(0, "der Titel der Gruppe bleibt bei ihrer ersten Zeile");

        table.Rows[2].Format.Font.Bold.Should().BeFalse();
        table.Rows[2].Borders.Bottom.Width.Point.Should().BeGreaterThan(0, "feine Linie unter einer gewöhnlichen Zeile");
        table.Rows[3].KeepWith.Should().BeGreaterThan(0, "die Zwischensumme bleibt bei ihrer letzten Zeile");

        var subtotal = table.Rows[4];
        subtotal.Borders.Top.Width.Point.Should().BeGreaterThan(0);
        subtotal.Format.Font.Bold.Should().BeFalse();

        var total = table.Rows[5];
        total.Format.Font.Bold.Should().BeTrue();
        total.Borders.Top.Width.Point.Should().BeGreaterThan(0);
        var doubleRule = table.Rows[6];
        doubleRule.Borders.Top.Width.Point.Should().BeGreaterThan(0);
        doubleRule.Borders.Bottom.Width.Point.Should().BeGreaterThan(0);
        doubleRule.Height.Point.Should().BeLessThan(3);

        table.Columns[0].Format.Alignment.Should().Be(ParagraphAlignment.Left);
        table.Columns[1].Format.Alignment.Should().Be(ParagraphAlignment.Right, "Zahlen stehen rechtsbündig");
        foreach (var row in table.Rows.OfType<Row>())
        {
            row.Borders.Left.Width.Point.Should().Be(0, "keine senkrechten Linien");
            row.Borders.Right.Width.Point.Should().Be(0, "keine senkrechten Linien");
        }

        var pdf = await PrintTestKit.RenderAsync(document);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("GruppeATeil110.00Teil220.00ZwischensummeA30.00Total30.00");
    }

    [Fact]
    public void Spaltenbreiten_teilen_den_Rest_und_passen_in_den_Satzspiegel()
    {
        PrintDocumentBuilder.ColumnWidths([new("A", 20), new("B", 0), new("C", 0)], 160).Should().Equal(20, 70, 70);
        PrintDocumentBuilder.ColumnWidths([new("A", 100), new("B", 100)], 160).Should().Equal(80, 80);
        PrintDocumentBuilder.ColumnWidths([new("A", 0)], 160).Should().Equal(160);
    }

    [Fact]
    public async Task Fehlende_Zellen_bleiben_leer_und_zu_viele_Zellen_sind_ein_Fehler()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintTestKit.Document(new PrintTable(TwoColumns, [new PrintTableRow(["Nur eine Zelle"])])));
        using (var probe = PrintTestKit.Open(pdf))
        {
            probe.PageText(1).Should().Contain("NureineZelle");
        }

        var act = () => PrintTestKit.RenderAsync(PrintTestKit.Document(new PrintTable(TwoColumns, [new PrintTableRow(["a", "b", "c"])])));
        await act.Should().ThrowAsync<PrintDocumentException>().WithMessage("*3 Zellen*2 Spalten*");
    }

    // ---- Formatierter Text und reiner Text ----

    [Fact]
    public async Task Formatierter_Text_mit_Auszeichnung_Listen_und_Zeilenumbruch()
    {
        const string richText =
            "<p><strong>Fett</strong> <em>Kursiv</em> <u>Unterstrichen</u> <strong><em>Beides</em></strong></p>"
            + "<p>Erste Zeile<br>Zweite Zeile</p>"
            + "<ul><li>Punkt A</li><li>Punkt B</li></ul>"
            + "<ol><li>Schritt Eins</li><li>Schritt Zwei</li></ol>"
            + "<p>Spalte\tnach Tabulator</p>";
        var document = PrintTestKit.Document(new PrintRichText(richText));

        var prepared = PrintTestKit.Renderer.Prepare(document);
        var objects = PrintTestKit.Walk(prepared.Document);
        var formatted = objects.OfType<FormattedText>().ToList();
        formatted.Should().Contain(text => text.Bold && !text.Italic);
        formatted.Should().Contain(text => text.Italic && !text.Bold);
        formatted.Should().Contain(text => text.Bold && text.Italic);
        formatted.Should().Contain(text => text.Underline == Underline.Single);
        objects.OfType<Character>().Should().Contain(character => character.SymbolName == SymbolName.LineBreak);
        objects.OfType<Character>().Should().Contain(character => character.SymbolName == SymbolName.Tab);

        var pdf = await PrintTestKit.RenderAsync(document);
        using var probe = PrintTestKit.Open(pdf);
        var text = probe.PageText(1);
        text.Should().Contain("FettKursivUnterstrichenBeides");
        text.Should().Contain("ErsteZeileZweiteZeile");
        text.Should().Contain("•PunktA•PunktB");
        text.Should().Contain("1.SchrittEins2.SchrittZwei");
        text.Should().Contain("SpaltenachTabulator");
        var fonts = probe.FontNames(1);
        fonts.Should().Contain(name => name.Contains("Bold", StringComparison.OrdinalIgnoreCase));
        fonts.Should().Contain(name => name.Contains("Italic", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Umlaute_und_Anfuehrungszeichen_bleiben_erhalten()
    {
        const string text = "Grüsse aus Zürich: «Offerte» für Müller & Söhne – Ça va, perché, Straße, € 1'250.–";
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = text,
            Address = new PrintAddressBlock([text]),
            Info = [new PrintInfoLine("Betreff", text)],
            Blocks =
            [
                new PrintHeading(text),
                new PrintRichText(RichText.FromPlainText(text)),
                new PrintTable(TwoColumns, [new PrintTableRow([text, "1.00"])]),
            ],
        });

        using var probe = PrintTestKit.Open(pdf);
        probe.Document.Info.Title.Should().Be(text);
        probe.CountOnPage(1, text).Should().Be(5, "Adresse, Infozeile, Überschrift, formatierter Text und Zelle");
    }

    [Fact]
    public async Task Texte_aus_Daten_werden_nie_als_Formatierung_oder_Feld_gedeutet()
    {
        string[] samples =
        [
            "<strong>nicht fett</strong>",
            "&amp; &lt;b&gt;",
            "[[BriefAnrede]]",
            "{PAGE} \\field{NUMPAGES} \\pagebreak",
            "<script>alert(1)</script>",
        ];
        var control = "Steuer" + (char)1 + "zeichen" + (char)0x7 + (char)0x1B + "[0m" + (char)0xD800 + "Ende";
        var blocks = new List<PrintBlock>();
        foreach (var sample in samples)
        {
            blocks.Add(new PrintHeading(sample));
            blocks.Add(new PrintKeyValues([new PrintInfoLine(sample, sample)]));
            blocks.Add(new PrintTable(TwoColumns, [new PrintTableRow([sample, sample])]));
            blocks.Add(new PrintSignature(sample));
        }

        blocks.Add(new PrintHeading(control));

        // Zeichen, die die Schrift nicht kennt (Emoji, chinesische Schrift), brechen den Druck nicht ab.
        blocks.Add(new PrintHeading("Smiley " + char.ConvertFromUtf32(0x1F600) + " und " + (char)0x6F22 + (char)0x5B57));
        blocks.Add(new PrintTable(TwoColumns, [new PrintTableRow([char.ConvertFromUtf32(0x1F44D) + "Daumen", "x"])]));
        var document = new PrintDocument
        {
            Title = "<b>Titel</b>",
            Letterhead = new PrintLetterhead { SenderLine = samples[0], ShowPageNumbers = false },
            Address = new PrintAddressBlock(samples),
            Info = [new PrintInfoLine(samples[1], samples[2])],
            Blocks = blocks,
        };

        var prepared = PrintTestKit.Renderer.Prepare(document);
        var objects = PrintTestKit.Walk(prepared.Document);
        objects.OfType<PageField>().Should().BeEmpty("ohne Seitenzahl im Briefkopf gibt es kein Feld");
        objects.OfType<NumPagesField>().Should().BeEmpty();
        objects.OfType<FormattedText>().Should().NotContain(text => text.Bold, "nur formatierter Text kennt Auszeichnung");

        var pdf = await PrintTestKit.RenderAsync(document);
        using var probe = PrintTestKit.Open(pdf);
        probe.Document.Info.Title.Should().Be("<b>Titel</b>");
        var all = probe.AllText();
        foreach (var sample in samples)
        {
            var count = 0;
            var needle = PdfProbe.Compact(sample);
            for (var index = all.IndexOf(needle, StringComparison.Ordinal); index >= 0; index = all.IndexOf(needle, index + 1, StringComparison.Ordinal))
            {
                count++;
            }

            count.Should().BeGreaterThanOrEqualTo(6, $"«{sample}» steht als Text in Überschrift, Liste, Zelle, Gruss und Adresse");
        }

        all.Should().Contain("Steuerzeichen[0mEnde");
    }

    [Fact(Timeout = 120_000)]
    public async Task Uebergrosse_Inhalte_brechen_den_Druck_nicht_ab()
    {
        var tallCell = string.Join("\n", Enumerable.Range(1, 250).Select(index => "Zeile " + index));
        var manyParagraphs = string.Concat(Enumerable.Range(1, 150).Select(index => $"<p>Absatz {index}</p>"));
        var longWord = new string('W', 300);
        var document = new PrintDocument
        {
            Title = "Gross",
            Letterhead = new PrintLetterhead { HeaderRichText = manyParagraphs, FooterRichText = manyParagraphs, SenderLine = longWord },
            Address = new PrintAddressBlock(Enumerable.Range(1, 100).Select(index => "Adresszeile " + index).ToList()),
            Info = [new PrintInfoLine(longWord, longWord)],
            Blocks =
            [
                new PrintHeading(longWord),
                new PrintTable([new PrintTableColumn("Schmal", 12), new PrintTableColumn("Breit", 0)], [new PrintTableRow([longWord, tallCell])]),
                new PrintTable([new PrintTableColumn("A", 0)], [new PrintTableRow([tallCell], PrintRowStyle.GroupHeader)]),
            ],
        };

        var pdf = await PrintTestKit.RenderAsync(document);

        using var probe = PrintTestKit.Open(pdf);
        probe.AllText().Should().Contain("Zeile250");
    }

    // ---- Briefkopf, Adresse, Bilder ----

    [Theory]
    [InlineData(PrintAddressWindowSide.Left, 25, 118)]
    [InlineData(PrintAddressWindowSide.Right, 118, 25)]
    public void Adresse_steht_im_Fenster_des_Couverts_und_die_Infozeilen_daneben(PrintAddressWindowSide side, double addressLeftMm, double infoLeftMm)
    {
        var prepared = PrintTestKit.Renderer.Prepare(PrintSamples.Offer(side));

        var info = prepared.Renderer.GetRenderInfoFromPage(1)!.Single(item => item.DocumentObject is Table { Tag: PrintTags.Address });
        var table = (Table)info.DocumentObject;
        var area = info.LayoutInfo.ContentArea;
        area.Y.Millimeter.Should().BeApproximately(PrintDocumentBuilder.AddressTopMm, 0.5, "Oberkante des Fensters");

        var columns = table.Columns.OfType<Column>().Select(column => column.Width.Millimeter).ToList();
        columns.Should().HaveCount(3);
        var start = area.X.Millimeter + table.Rows.LeftIndent.Millimeter;
        var addressColumn = side == PrintAddressWindowSide.Left ? 0 : 2;
        var infoColumn = 2 - addressColumn;
        (start + columns.Take(addressColumn).Sum()).Should().BeApproximately(addressLeftMm, 0.5, "linke Kante der Adresse");
        (start + columns.Take(infoColumn).Sum()).Should().BeApproximately(infoLeftMm, 0.5, "linke Kante der Infozeilen");
        (start + columns.Sum()).Should().BeLessThanOrEqualTo(210 - 20 + 0.5, "nichts ragt in den rechten Rand");
    }

    [Theory]
    [InlineData("image/png", PrintLogoPosition.Left)]
    [InlineData("image/png", PrintLogoPosition.Center)]
    [InlineData("image/jpeg", PrintLogoPosition.Right)]
    [InlineData("image/jpeg", PrintLogoPosition.Left)]
    public async Task Logo_als_PNG_oder_JPEG_aus_Bytes(string contentType, PrintLogoPosition position)
    {
        var content = contentType == "image/png" ? TestImages.PlaceholderLogoPng() : TestImages.Jpeg(240, 80, 0x16, 0x3A, 0x5F);
        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Logo",
            Letterhead = new PrintLetterhead
            {
                Logo = new PrintImage(content, contentType),
                LogoPosition = position,
                HeaderRichText = "<p><strong>Kopf</strong> Text</p>",
                SenderLine = "Absender",
            },
            Address = new PrintAddressBlock(["Empfänger AG", "Weg 1", "3000 Bern"]),
            Blocks = [new PrintHeading("Betreff")],
        });

        using var probe = PrintTestKit.Open(pdf);
        probe.ImageCount(1).Should().Be(1);
        probe.PageText(1).Should().Contain("KopfText").And.Contain("AbsenderEmpfängerAG");
    }

    [Fact]
    public async Task Unterschrift_mit_Bild_und_mit_freiem_Platz()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintTestKit.Document(
            new PrintSignature("Freundliche Grüsse", new PrintImage(TestImages.Jpeg(300, 100, 0x20, 0x20, 0x60), "image/jpeg")),
            new PrintSignature("Mit freundlichen Grüssen\nAbteilung Verkauf")));

        using var probe = PrintTestKit.Open(pdf);
        probe.ImageCount(1).Should().Be(1);
        probe.PageText(1).Should().Contain("FreundlicheGrüsse").And.Contain("MitfreundlichenGrüssenAbteilungVerkauf");
    }

    public static TheoryData<string, byte[]> InvalidImages()
    {
        var png = TestImages.Png(16, 16, 0x10, 0x20, 0x30);
        var damaged = (byte[])png.Clone();
        for (var index = 41; index < damaged.Length - 12; index++)
        {
            damaged[index] = 0xA5;
        }

        var tooLarge = new byte[(2 * 1024 * 1024) + 1];
        png.CopyTo(tooLarge, 0);

        return new TheoryData<string, byte[]>
        {
            { "leer", [] },
            { "GIF", Encoding.ASCII.GetBytes("GIF89a.....;") },
            { "SVG", Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>") },
            { "nur die Kennung von PNG", png[..8] },
            { "PNG ohne Bilddaten", png[..33] },
            { "PNG mit beschädigten Bilddaten", damaged },
            { "nur die Kennung von JPEG", [0xFF, 0xD8, 0xFF, 0xE0, 0, 16] },
            { "grösser als 2 MB", tooLarge },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidImages))]
    public async Task Ungueltiges_Logo_fuehrt_zu_PrintDocumentException(string name, byte[] content)
    {
        var act = () => PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = "Logo",
            Letterhead = new PrintLetterhead { Logo = new PrintImage(content, "image/png") },
        });

        (await act.Should().ThrowAsync<PrintDocumentException>(name)).Which.Message.Should().StartWith("Das Logo");
    }

    [Fact]
    public async Task Ungueltiges_Bild_der_Unterschrift_fuehrt_zu_PrintDocumentException()
    {
        var act = () => PrintTestKit.RenderAsync(PrintTestKit.Document(
            new PrintSignature("Gruss", new PrintImage(Encoding.ASCII.GetBytes("kein Bild"), "image/jpeg"))));

        await act.Should().ThrowAsync<PrintDocumentException>().WithMessage("Das Bild der Unterschrift*");
    }

    // ---- Schrift ----

    [Fact]
    public async Task Unbekannte_Schrift_faellt_auf_die_Vorgabe_zurueck()
    {
        var document = PrintTestKit.Document(new PrintHeading("Schrift"), new PrintRichText("<p>Text</p>")) with
        {
            Page = PrintPageSetup.A4Portrait with { FontName = "Gibt es nicht 4711" },
        };

        var prepared = PrintTestKit.Renderer.Prepare(document);
        var pdf = await PrintTestKit.RenderAsync(document);

        prepared.FontName.Should().Be(PrintFontCatalog.Shared.ResolveFamily(null));
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("SchriftText");
        if (OperatingSystem.IsWindows())
        {
            prepared.FontName.Should().Be("Arial");
            probe.FontNames(1).Should().Contain(name => name.Contains("Arial", StringComparison.OrdinalIgnoreCase));
        }
    }
}
