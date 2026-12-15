using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Barcodes;
using MigraDoc.DocumentObjectModel.Tables;
using MigraImage = MigraDoc.DocumentObjectModel.Shapes.Image;

namespace Helios.Shared.Printing.Tests.Pictures;

/// <summary>Baustein <see cref="PrintPicture"/>: Prüfung, Einpassen, Grenze 10 MB, Lage im Fluss.</summary>
public sealed class PrintPictureTests
{
    private static PrintImage Png(int width, int height) => new(TestImages.Png(width, height, 0x16, 0x3A, 0x5F), "image/png");

    private static Action Check(PrintDocument document) => () => PrintDocumentChecker.Check(document);

    /// <summary>PNG mit zufälligen Bildpunkten: lässt sich kaum packen und wird so gross wie verlangt.</summary>
    private static PrintImage Noise(int width, int height)
    {
        var random = new Random(7);
        return new PrintImage(
            TestImages.Png(width, height, (_, _) => ((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255)),
            "image/png");
    }

    [Theory]
    [InlineData(400, 200, 100, 100, 100, 50)]
    [InlineData(100, 400, 100, 100, 25, 100)]
    [InlineData(10, 10, 50, 30, 30, 30)]
    public void Bild_wird_mit_gleichem_Seitenverhaeltnis_in_die_Flaeche_eingepasst(
        int pixelWidth, int pixelHeight, double maxWidth, double maxHeight, double width, double height)
    {
        var fitted = PrintPictures.Fit(new PrintPicture(Png(pixelWidth, pixelHeight), maxWidth, maxHeight), highestMm: 250);

        fitted.WidthMm.Should().BeApproximately(width, 0.001);
        fitted.HeightMm.Should().BeApproximately(height, 0.001);
        fitted.Interpolate.Should().BeTrue();
    }

    [Fact]
    public void Hoehe_richtet_sich_nach_dem_Platz_der_Seite()
    {
        var fitted = PrintPictures.Fit(new PrintPicture(Png(100, 100), 150, 150), highestMm: 80);

        fitted.HeightMm.Should().BeApproximately(80, 0.001);
        fitted.WidthMm.Should().BeApproximately(80, 0.001);
    }

    [Fact]
    public void Pruefung_der_Flaeche_und_des_Inhalts()
    {
        Check(PrintTestKit.Document(new PrintPicture(Png(10, 10), 165, 257))).Should().NotThrow();
        Check(PrintTestKit.Document(new PrintPicture(Png(10, 10), 0, 50))).Should().Throw<PrintDocumentException>().WithMessage("*Breite eines Bilds*");
        Check(PrintTestKit.Document(new PrintPicture(Png(10, 10), 166, 50))).Should().Throw<PrintDocumentException>().WithMessage("*Breite eines Bilds*");
        Check(PrintTestKit.Document(new PrintPicture(Png(10, 10), 50, 258))).Should().Throw<PrintDocumentException>().WithMessage("*Höhe eines Bilds*");
        Check(PrintTestKit.Document(new PrintPicture(new PrintImage([], "image/png"), 50, 50))).Should().Throw<PrintDocumentException>().WithMessage("*leer*");
        Check(PrintTestKit.Document(new PrintPicture(new PrintImage(new byte[PrintBarcodeRules.PictureMaxBytes + 1], "image/png"), 50, 50)))
            .Should().Throw<PrintDocumentException>().WithMessage("*10 MB*");
    }

    [Fact]
    public async Task Kein_PNG_oder_JPEG_wird_beim_Erzeugen_abgelehnt()
    {
        var act = () => PrintTestKit.RenderAsync(PrintTestKit.Document(
            new PrintPicture(new PrintImage("GIF89a-kein-Bild"u8.ToArray(), "image/gif"), 50, 50)));

        await act.Should().ThrowAsync<PrintDocumentException>().WithMessage("*PNG oder JPEG*");
    }

    [Fact]
    public async Task Bild_ueber_2_MB_bis_10_MB_wird_gedruckt()
    {
        var picture = Noise(900, 900);
        picture.Content.Length.Should().BeGreaterThan(2 * 1024 * 1024).And.BeLessThan(PrintBarcodeRules.PictureMaxBytes);

        var pdf = await PrintTestKit.RenderAsync(PrintTestKit.Document(new PrintHeading("Infoblatt"), new PrintPicture(picture, 120, 100)));

        using var probe = PrintTestKit.Open(pdf);
        probe.ImageCount(1).Should().Be(1);
        pdf.PageCount.Should().Be(1);
    }

    [Fact]
    public async Task JPEG_wird_gedruckt()
    {
        var pdf = await PrintTestKit.RenderAsync(PrintTestKit.Document(
            new PrintPicture(new PrintImage(TestImages.Jpeg(64, 48, 200, 30, 30), "image/jpeg"), 80, 60, PrintAlignment.Center)));

        using var probe = PrintTestKit.Open(pdf);
        probe.ImageCount(1).Should().Be(1);
    }

    [Fact]
    public void Bild_steht_ausgerichtet_und_geglaettet_im_Fluss()
    {
        var prepared = PrintTestKit.Renderer.Prepare(PrintTestKit.Document(
            new PrintHeading("Infoblatt"),
            new PrintPicture(Png(300, 200), 90, 90, PrintAlignment.Center),
            new PrintHeading("Danach")));

        var table = PrintTestKit.FindTable(prepared.Document, PrintTags.FlowImage);
        table.Rows.Alignment.Should().Be(RowAlignment.Center);
        var image = PrintTestKit.Walk(table).OfType<MigraImage>().Single();
        image.Width.Millimeter.Should().BeApproximately(90, 0.01);
        image.Height.Millimeter.Should().BeApproximately(60, 0.01);
        image.Interpolate.Should().BeTrue();
        prepared.PageCount.Should().Be(1);
    }

    [Fact]
    public async Task Ein_hohes_Bild_passt_auch_mit_Fusszeile_auf_eine_Seite()
    {
        var document = PrintTestKit.Document(new PrintPicture(Png(100, 400), 165, 257)) with { Letterhead = PrintTestKit.PageNumbersOnly };

        var pdf = await PrintTestKit.RenderAsync(document);

        pdf.PageCount.Should().Be(1);
    }
}
