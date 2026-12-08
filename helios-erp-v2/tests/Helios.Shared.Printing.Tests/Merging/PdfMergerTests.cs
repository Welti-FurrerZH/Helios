using System.Text;
using FluentAssertions;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Tests.Merging;

/// <summary>
/// <see cref="PdfMerger"/> (Entwurf Materialschein 8.4, Paket PZ): Dateien in der gegebenen Reihenfolge,
/// jede mit ihren Seitenzahlen; Grenzen 200 Dateien (je Vorkommen) und 50 MB (jedes Array einmal);
/// leere Liste und unlesbare Datei mit deutscher Meldung; Titel und Ersteller «Helios ERP».
/// </summary>
public sealed class PdfMergerTests
{
    private static readonly PdfMerger Merger = new();

    /// <summary>Ein Schein mit Überschrift je Seite und «Seite n von m» im Fuss.</summary>
    private static async Task<byte[]> SlipAsync(string name, int pages = 1, string language = "de")
    {
        var blocks = new List<PrintBlock>();
        for (var page = 1; page <= pages; page++)
        {
            if (page > 1)
            {
                blocks.Add(new PrintPageBreak());
            }

            blocks.Add(new PrintHeading($"{name} Blatt {page}"));
        }

        var pdf = await PrintTestKit.RenderAsync(new PrintDocument
        {
            Title = name,
            Language = language,
            Letterhead = PrintTestKit.PageNumbersOnly,
            Blocks = blocks,
        });
        return pdf.Content;
    }

    [Fact]
    public async Task Eine_Datei_bleibt_mit_Text_und_Seitenzahlen_erhalten()
    {
        var slip = await SlipAsync("Lieferschein 305-00012-M1", pages: 2);

        var merged = await Merger.MergeAsync([slip], "Lieferscheine-08.12.2026");

        merged.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(merged);
        probe.PageText(1).Should().Contain("Lieferschein305-00012-M1Blatt1").And.Contain("Seite1von2");
        probe.PageText(2).Should().Contain("Lieferschein305-00012-M1Blatt2").And.Contain("Seite2von2");
        probe.Document.Info.Title.Should().Be("Lieferscheine-08.12.2026");
        probe.Document.Info.Creator.Should().Be("Helios ERP");
        probe.Document.Info.Author.Should().Be("Helios ERP");
        probe.Document.Language.Should().Be("de");
    }

    [Fact]
    public async Task Drei_Dateien_in_der_gegebenen_Reihenfolge_jede_mit_ihren_Seitenzahlen()
    {
        var first = await SlipAsync("Erster", pages: 1);
        var second = await SlipAsync("Zweiter", pages: 2);
        var third = await SlipAsync("Dritter", pages: 1);

        var merged = await Merger.MergeAsync([third, first, second], "Auftragsscheine");

        merged.PageCount.Should().Be(4);
        using var probe = PrintTestKit.Open(merged);
        probe.PageText(1).Should().Contain("DritterBlatt1").And.Contain("Seite1von1");
        probe.PageText(2).Should().Contain("ErsterBlatt1").And.Contain("Seite1von1");
        probe.PageText(3).Should().Contain("ZweiterBlatt1").And.Contain("Seite1von2");
        probe.PageText(4).Should().Contain("ZweiterBlatt2").And.Contain("Seite2von2");
        probe.AllText().Should().NotContain("Seite1von4", "jede Datei behält ihre eigenen Seitenzahlen");
    }

    [Fact]
    public async Task Ein_Ergebnis_laesst_sich_wieder_anhaengen()
    {
        var first = await SlipAsync("Erster");
        var second = await SlipAsync("Zweiter");
        var both = await Merger.MergeAsync([first, second], "Beide");

        var merged = await Merger.MergeAsync([both.Content, first], "Drei");

        merged.PageCount.Should().Be(3);
        using var probe = PrintTestKit.Open(merged);
        probe.PageText(3).Should().Contain("ErsterBlatt1");
    }

    [Fact]
    public async Task Kopien_desselben_Arrays_haengen_die_Seiten_mehrfach_an_ohne_den_Inhalt_zu_verdoppeln()
    {
        var blank = await SlipAsync("Material");
        var single = await Merger.MergeAsync([blank], "Materialschein-leer");

        var copies = await Merger.MergeAsync([blank, blank, blank], "Materialschein-leer");

        copies.PageCount.Should().Be(3);
        using var probe = PrintTestKit.Open(copies);
        for (var page = 1; page <= 3; page++)
        {
            probe.PageText(page).Should().Contain("MaterialBlatt1").And.Contain("Seite1von1");
        }

        copies.Content.Length.Should().BeLessThan(2 * single.Content.Length, "Schriften und Inhalt stehen nur einmal im Ergebnis");
    }

    [Fact]
    public async Task Gleicher_Inhalt_in_verschiedenen_Arrays_ergibt_ebenfalls_alle_Seiten()
    {
        var blank = await SlipAsync("Material");
        var copy = (byte[])blank.Clone();

        var merged = await Merger.MergeAsync([blank, copy], "Zwei");

        merged.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(merged);
    }

    [Fact]
    public async Task Hoechstens_200_Dateien()
    {
        var blank = await SlipAsync("Material");

        var limit = await Merger.MergeAsync([.. Enumerable.Repeat(blank, PdfMergeLimits.MaxFiles)], "Grenze");
        var tooMany = () => Merger.MergeAsync([.. Enumerable.Repeat(blank, PdfMergeLimits.MaxFiles + 1)], "Zu viele");

        PdfMergeLimits.MaxFiles.Should().Be(200);
        limit.PageCount.Should().Be(200);
        using (PrintTestKit.Open(limit))
        {
        }

        (await tooMany.Should().ThrowAsync<PrintDocumentException>())
            .WithMessage("Es lassen sich höchstens 200 PDF-Dateien in einem Druck zusammenfügen (übergeben: 201). Bitte weniger auswählen.");
    }

    [Fact]
    public async Task Hoechstens_50_MB_zusammen_jedes_Array_zaehlt_einmal()
    {
        // Die Arrays sind keine PDFs: «nicht lesbar» heisst, die Grössenprüfung ist bestanden und die
        // erste Datei wurde geöffnet; «grösser als 50 MB» heisst, es wurde nichts geöffnet.
        const string sizeMessage = "Die PDF-Dateien sind zusammen grösser als 50 MB. Bitte weniger auswählen.";
        const string unreadableMessage = "Die PDF-Datei 1 ist nicht lesbar oder geschützt.";
        var first = new byte[25 * 1024 * 1024];
        var second = new byte[25 * 1024 * 1024];
        var oneByteMore = new byte[1];

        // Zwei verschiedene Arrays zu 25 MB: genau 50 MB, zulässig.
        var atLimit = () => Merger.MergeAsync([first, second], "Grenze");
        // Dazu ein drittes, verschiedenes Array mit 1 Byte: über der Grenze.
        var overLimit = () => Merger.MergeAsync([first, second, oneByteMore], "Zu gross");
        // Kopien derselben Arrays zählen nicht nochmals (z. B. 50 Kopien des leeren Materialscheins).
        var copies = () => Merger.MergeAsync([first, second, first, second, first, .. Enumerable.Repeat(second, 45)], "Kopien");

        PdfMergeLimits.MaxTotalBytes.Should().Be(50L * 1024 * 1024);
        (await atLimit.Should().ThrowAsync<PrintDocumentException>()).WithMessage(unreadableMessage);
        (await overLimit.Should().ThrowAsync<PrintDocumentException>()).WithMessage(sizeMessage);
        (await copies.Should().ThrowAsync<PrintDocumentException>()).WithMessage(unreadableMessage);
    }

    [Fact]
    public async Task Fuenfzig_Kopien_eines_Scheins_ueber_1_MB_scheitern_nicht_an_der_Groessengrenze()
    {
        // Ein leerer Materialschein mit grossem Logo ist über 1 MB; 50 Kopien desselben Arrays wären
        // je Vorkommen gezählt über 50 MB, im Ergebnis steht der Schein aber nur einmal.
        var blank = Larger(await SlipAsync("Material"), 1024 * 1024);
        blank.Length.Should().BeGreaterThan(1024 * 1024);
        (50L * blank.Length).Should().BeGreaterThan(PdfMergeLimits.MaxTotalBytes);

        var merged = await Merger.MergeAsync([.. Enumerable.Repeat(blank, 50)], "Materialschein-leer");
        var separate = () => Merger.MergeAsync([.. Enumerable.Range(0, 50).Select(_ => (byte[])blank.Clone())], "Getrennt");

        merged.PageCount.Should().Be(50);
        merged.Content.Length.Should().BeLessThan(blank.Length, "der Inhalt steht nur einmal im Ergebnis");
        using (var probe = PrintTestKit.Open(merged))
        {
            probe.PageText(50).Should().Contain("MaterialBlatt1").And.Contain("Seite1von1");
        }

        (await separate.Should().ThrowAsync<PrintDocumentException>("50 verschiedene Arrays zählen je einmal"))
            .WithMessage("Die PDF-Dateien sind zusammen grösser als 50 MB. Bitte weniger auswählen.");
    }

    /// <summary>
    /// Vergrössert ein gültiges PDF um einen Kommentar: Danach folgt nochmals der Verweis auf die
    /// bestehende Querverweistabelle, die Versätze bleiben gleich, das PDF bleibt lesbar.
    /// </summary>
    private static byte[] Larger(byte[] pdf, int extraBytes)
    {
        const string marker = "startxref";
        var text = Encoding.Latin1.GetString(pdf);
        var at = text.LastIndexOf(marker, StringComparison.Ordinal);
        at.Should().BeGreaterThan(0);
        var offset = string.Concat(text[(at + marker.Length)..].SkipWhile(char.IsWhiteSpace).TakeWhile(char.IsAsciiDigit));
        offset.Should().NotBeEmpty();

        using var result = new MemoryStream();
        result.Write(pdf);
        result.Write("\n%"u8);
        var filler = new byte[extraBytes];
        Array.Fill(filler, (byte)'x');
        result.Write(filler);
        result.Write(Encoding.ASCII.GetBytes($"\n{marker}\n{offset}\n%%EOF\n"));
        return result.ToArray();
    }

    [Fact]
    public async Task Leere_Liste_wird_mit_deutscher_Meldung_abgelehnt()
    {
        var none = () => Merger.MergeAsync([], "Nichts");

        (await none.Should().ThrowAsync<PrintDocumentException>())
            .WithMessage("Es wurde keine PDF-Datei zum Zusammenfügen übergeben.");
    }

    [Fact]
    public async Task Leere_oder_unlesbare_Datei_wird_mit_ihrer_Stelle_gemeldet()
    {
        var slip = await SlipAsync("Erster");

        var empty = () => Merger.MergeAsync([slip, []], "Leer");
        var garbage = () => Merger.MergeAsync([slip, slip, Encoding.ASCII.GetBytes("kein PDF, nur Text")], "Unlesbar");
        var fakeHeader = () => Merger.MergeAsync([Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n")], "Nur Kopf");

        (await empty.Should().ThrowAsync<PrintDocumentException>()).WithMessage("Die PDF-Datei 2 ist leer.");
        (await garbage.Should().ThrowAsync<PrintDocumentException>()).WithMessage("Die PDF-Datei 3 ist nicht lesbar oder geschützt.");
        (await fakeHeader.Should().ThrowAsync<PrintDocumentException>()).WithMessage("Die PDF-Datei 1 ist nicht lesbar oder geschützt.");
    }

    [Fact]
    public async Task Sprache_kommt_von_der_ersten_Datei()
    {
        var french = await SlipAsync("Bulletin", language: "fr");
        var german = await SlipAsync("Schein", language: "de");

        var merged = await Merger.MergeAsync([french, german], "Gemischt");

        using var probe = PrintTestKit.Open(merged);
        probe.Document.Language.Should().Be("fr");
    }

    [Fact]
    public async Task Abbruch_und_fehlende_Liste()
    {
        var slip = await SlipAsync("Erster");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var cancelled = () => Merger.MergeAsync([slip], "Abbruch", cancellation.Token);
        var missing = () => Merger.MergeAsync(null!, "Ohne Liste");

        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        await missing.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Ist_ein_IPdfMerger()
    {
        IPdfMerger merger = new PdfMerger();

        merger.Should().BeOfType<PdfMerger>();
    }
}
