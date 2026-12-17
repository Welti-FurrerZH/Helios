using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Shared.Application.Printing;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Printing;

/// <summary>Etiketten und Infoblatt (WR-M60, WR-M62, WR-M63): ein Etikett je Seite, Format aus den Einstellungen.</summary>
public sealed class WmsLabelFactoryTests
{
    [Fact]
    public void Seriennummer_Etiketten_je_eine_Seite_mit_QR_Nummer_und_gekuerzter_Bezeichnung()
    {
        var labels = new[]
        {
            new WmsSerialLabel("00000017-00000001", "ART-1", new string('x', 60), "GM"),
            new WmsSerialLabel("00000017-00000002", "ART-2", "Stuhl", "GM"),
        };

        var document = WmsLabelFactory.SerialLabels(labels, new WmsLabelSize(100, 50));

        document.Page.WidthMm.Should().Be(100);
        document.Page.HeightMm.Should().Be(50);
        document.Letterhead.Should().BeNull();
        document.Blocks.OfType<PrintPageBreak>().Should().HaveCount(1);
        document.Blocks.OfType<PrintBarcode>().Select(code => (code.Text, code.Symbology)).Should().Equal(
            ("00000017-00000001", PrintBarcodeSymbology.QrCode),
            ("00000017-00000002", PrintBarcodeSymbology.QrCode));
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal("00000017-00000001", "00000017-00000002");
        var name = document.Blocks.OfType<PrintKeyValues>().First().Lines.Single(line => line.Label == "Bezeichnung").Value;
        name.Should().HaveLength(WmsLabelFactory.SerialNameLength).And.EndWith("\x2026");
    }

    [Fact]
    public void Lagerplatz_Etiketten_mit_Pfeil_nach_Ebene_und_Code_128_in_der_Groesse_der_Vorlage()
    {
        var labels = new[] { new WmsBinLabel("WF-00-01-01", "00"), new WmsBinLabel("WF-02-01-01", "02") };

        var document = WmsLabelFactory.BinLabels(labels, new WmsLabelSize(200, 65));

        document.Page.WidthMm.Should().Be(200);
        document.Page.HeightMm.Should().Be(65);
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal(
            "\x2193  WF-00-01-01  \x2193",
            "\x2191  WF-02-01-01  \x2191");
        document.Blocks.OfType<PrintBarcode>().Should().AllSatisfy(code =>
        {
            code.Symbology.Should().Be(PrintBarcodeSymbology.Code128);
            code.WidthMm.Should().Be(169);
            code.HeightMm.Should().Be(31);
        });
        WmsLabelFactory.BinBarcodeSize(new WmsLabelSize(100, 50)).Should().Be((90d, 25.8d));
    }

    [Fact]
    public void Infoblatt_mit_Layout_Massen_und_Bild()
    {
        var picture = new PrintImage([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "image/png");
        var sheets = new[]
        {
            new WmsInfoSheet("ART-1", "Galerie Muster", "Tisch", 120m, null, 75.5m, "Rot", "Holz", picture),
            new WmsInfoSheet("ART-2", "Galerie Muster", "Stuhl", null, null, null, "", "", null),
        };
        var layout = WmsPrintSamples.Layout();

        var document = WmsLabelFactory.InfoSheets(sheets, layout);

        document.Page.Should().Be(layout.Page);
        document.Letterhead.Should().Be(layout.Letterhead);
        document.Blocks.OfType<PrintPageBreak>().Should().HaveCount(1);
        document.Blocks.OfType<PrintPicture>().Should().ContainSingle();
        document.Blocks.OfType<PrintBarcode>().Select(code => code.Text).Should().Equal("ART-1", "ART-2");
        document.Blocks.OfType<PrintKeyValues>().First().Lines.Should().Contain(new PrintInfoLine("L / B / H", "120 / - / 75.5 cm"));
        document.Blocks.OfType<PrintKeyValues>().Last().Lines.Select(line => line.Label).Should().Equal("Lagerkunde", "Bezeichnung");
        WmsLabelFactory.InfoSheets(sheets, null).Letterhead.Should().BeNull();
    }

    [Fact]
    public void Bausteine_je_Eintrag_hoechstens_die_Konstante_jedes_Teildokument_unter_2000()
    {
        var picture = new PrintImage([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "image/png");
        var serials = Enumerable.Range(0, WmsPdfOutput.SerialLabelsPerDocument)
            .Select(index => new WmsSerialLabel($"SN-{index}", new string('A', 38), new string('x', 50), "GM"))
            .ToList();
        var bins = Enumerable.Range(0, WmsPdfOutput.BinLabelsPerDocument).Select(index => new WmsBinLabel($"WF-01-01-{index:D3}", "01")).ToList();
        var sheetCount = WmsPdfOutput.MaxBlocksPerDocument / WmsLabelFactory.InfoSheetBlocksPerSheet;
        var sheets = Enumerable.Range(0, sheetCount)
            .Select(index => new WmsInfoSheet($"ART-{index}", "Galerie Muster", "Tisch", 1m, 2m, 3m, "Rot", "Holz", picture))
            .ToList();

        var serialBlocks = WmsLabelFactory.SerialLabels(serials, new WmsLabelSize(100, 50)).Blocks.Count;
        var binBlocks = WmsLabelFactory.BinLabels(bins, new WmsLabelSize(200, 65)).Blocks.Count;
        var sheetBlocks = WmsLabelFactory.InfoSheets(sheets, null).Blocks.Count;

        serialBlocks.Should().Be((serials.Count * WmsLabelFactory.SerialBlocksPerLabel) - 1).And.BeLessThanOrEqualTo(WmsPdfOutput.MaxBlocksPerDocument);
        binBlocks.Should().Be((bins.Count * WmsLabelFactory.BinBlocksPerLabel) - 1).And.BeLessThanOrEqualTo(WmsPdfOutput.MaxBlocksPerDocument);
        sheetBlocks.Should().Be((sheets.Count * WmsLabelFactory.InfoSheetBlocksPerSheet) - 1).And.BeLessThanOrEqualTo(WmsPdfOutput.MaxBlocksPerDocument);
    }

    [Theory]
    [InlineData(450, WmsPdfOutput.SerialLabelsPerDocument, WmsLabelFactory.SerialBlocksPerLabel, 300)]
    [InlineData(10_000, WmsPdfOutput.SerialLabelsPerDocument, WmsLabelFactory.SerialBlocksPerLabel, 300)]
    [InlineData(600, WmsPdfOutput.BinLabelsPerDocument, WmsLabelFactory.BinBlocksPerLabel, 450)]
    [InlineData(2_000, WmsPdfOutput.SheetsPerDocument, WmsLabelFactory.InfoSheetBlocksPerSheet, 25)]
    [InlineData(10_000, WmsPdfOutput.SheetsPerDocument, WmsLabelFactory.InfoSheetBlocksPerSheet, 50)]
    [InlineData(1_000_000, WmsPdfOutput.SheetsPerDocument, WmsLabelFactory.InfoSheetBlocksPerSheet, 333)]
    [InlineData(1_000, 900, 6, 333)]
    public void Teilgroesse_nach_Bausteinen_und_Hoechstzahl_Dateien(int count, int preferred, int blocks, int expected)
    {
        var perDocument = WmsPdfOutput.PerDocument(count, preferred, blocks);

        perDocument.Should().Be(expected);
        (perDocument * blocks).Should().BeLessThanOrEqualTo(WmsPdfOutput.MaxBlocksPerDocument);
    }
}
