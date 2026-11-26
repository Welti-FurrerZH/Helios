using System.Diagnostics;
using System.Globalization;
using System.Text;
using FluentAssertions;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Tests;

/// <summary>
/// Die Musterdokumente und die Laufzeit eines grossen Dokuments. Mit der Umgebungsvariable
/// <c>HELIOS_PRINT_SAMPLES</c> werden die PDF-Dateien und die gemessene Laufzeit in diesen Ordner
/// geschrieben.
/// </summary>
public sealed class PrintSampleTests
{
    [Theory]
    [InlineData(PrintAddressWindowSide.Left, "muster-offerte.pdf")]
    [InlineData(PrintAddressWindowSide.Right, "muster-offerte-fenster-rechts.pdf")]
    public async Task Musterofferte_ueber_zwei_Seiten(PrintAddressWindowSide side, string fileName)
    {
        var pdf = await PrintTestKit.RenderAsync(PrintSamples.Offer(side));

        pdf.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(pdf);
        probe.Document.Info.Title.Should().Be("Offerte OF-2026-0147");
        probe.ImageCount(1).Should().Be(1, "das Logo steht auf der ersten Seite");
        probe.ImageCount(2).Should().Be(0, "Folgeseiten beginnen am oberen Rand ohne Briefkopf");

        var first = probe.PageText(1);
        first.Should().Contain("HeliosMusterAG·Werkstrasse5·8000Zürich", "Absenderzeile");
        first.Should().Contain("MusterImmobilienAGFrauAnnaBeispielBeispielstrasse12Postfach3000Bern");
        first.Should().Contain("Datum25.11.2026").And.Contain("OfferteOF-2026-0147");
        first.Should().Contain("SehrgeehrteFrauBeispiel").And.Contain("Wohnüberbauung«Seeblick»");
        first.Should().Contain("Pos.Art.-Nr.BezeichnungMengeEinh.PreisBetrag");
        first.Should().Contain("Seite1von2").And.Contain("MWST-Nr.CHE-000.000.000MWST");

        var second = probe.PageText(2);
        second.Should().Contain("Pos.Art.-Nr.BezeichnungMengeEinh.PreisBetrag", "der Tabellenkopf wird wiederholt");
        second.Should().Contain("Totalinkl.MWSTCHF");
        second.Should().Contain("FreundlicheGrüsseHeliosMusterAG").And.Contain("VerkaufInnendienst");
        second.Should().Contain("Seite2von2").And.Contain("MWST-Nr.CHE-000.000.000MWST");

        PrintSamples.WriteIfRequested(fileName, pdf.Content);
    }

    [Fact]
    public async Task Musterliste_ueber_mehrere_Seiten()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintSamples.List(400));

        pdf.PageCount.Should().BeGreaterThanOrEqualTo(5);
        using var probe = PrintTestKit.Open(pdf);
        for (var page = 1; page <= probe.PageCount; page++)
        {
            probe.CountOnPage(page, "Art.-Nr.BezeichnungLagerBestandPreisCHF").Should().Be(1, $"Kopfzeile auf Seite {page}");
            probe.PageText(page).Should().Contain($"Seite{page}von{probe.PageCount}");
        }

        probe.PageText(probe.PageCount).Should().Contain("A-10399");
        PrintSamples.WriteIfRequested("muster-liste.pdf", pdf.Content);
    }

    [Fact]
    public async Task Fuenftausend_Tabellenzeilen_in_vertretbarer_Zeit()
    {
        var document = PrintSamples.List(5000);
        var watch = Stopwatch.StartNew();
        var pdf = await PrintTestKit.RenderAsync(document);
        watch.Stop();

        pdf.PageCount.Should().BeGreaterThan(50);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(probe.PageCount).Should().Contain("A-14999").And.Contain($"Seite{pdf.PageCount}von{pdf.PageCount}");
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));

        var report = string.Create(
            CultureInfo.InvariantCulture,
            $"5'000 Tabellenzeilen: {pdf.PageCount} Seiten, {pdf.Content.Length / 1024} KB, {watch.Elapsed.TotalSeconds:0.00} s\n");
        PrintSamples.WriteIfRequested("laufzeit-5000-zeilen.txt", Encoding.UTF8.GetBytes(report));
    }
}
