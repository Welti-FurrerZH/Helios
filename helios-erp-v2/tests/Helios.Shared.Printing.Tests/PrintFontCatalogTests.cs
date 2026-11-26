using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Fonts;
using PdfSharp.Drawing;

namespace Helios.Shared.Printing.Tests;

/// <summary>Auflösung der Schriften: Systemschriften, Schriftordner aus der Einstellung, Rückfall auf die Vorgabe.</summary>
public sealed class PrintFontCatalogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-print-fonts-" + Guid.NewGuid().ToString("N"));

    public PrintFontCatalogTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Der Ordner bleibt im Temp, wenn eine Datei noch offen ist.
        }
    }

    [Fact]
    public void Systemschriften_enthalten_die_Vorgabe_Arial()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        PrintFontCatalog.Shared.Contains("Arial").Should().BeTrue();
        PrintFontCatalog.Shared.Contains("arial").Should().BeTrue("Gross- und Kleinschreibung zählen nicht");
        PrintFontCatalog.Shared.ResolveFamily("arial").Should().Be("Arial");
        PrintFontCatalog.Shared.ResolveFamily("Gibt es nicht").Should().Be("Arial");
        PrintFontCatalog.Shared.ResolveFamily(null).Should().Be("Arial");
        PrintFontCatalog.Shared.ResolveFamily("  ").Should().Be("Arial");
    }

    [Fact]
    public void Schriftordner_aus_der_Einstellung_wird_gelesen()
    {
        var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        var regular = Path.Combine(fonts, "arial.ttf");
        var bold = Path.Combine(fonts, "arialbd.ttf");
        if (!File.Exists(regular) || !File.Exists(bold))
        {
            return;
        }

        var sub = Directory.CreateDirectory(Path.Combine(_directory, "unter"));
        File.Copy(regular, Path.Combine(_directory, "Arial-Regular.ttf"));
        File.Copy(bold, Path.Combine(sub.FullName, "Arial-Bold.ttf"));
        File.WriteAllText(Path.Combine(_directory, "keine-schrift.ttf"), "Das ist keine Schrift.");

        var catalog = new PrintFontCatalog(includeSystemFonts: false, _directory);

        catalog.Families.Should().Equal("Arial");
        catalog.ResolveFamily("Helvetica Neue").Should().Be("Arial", "eine unbekannte Schrift fällt zurück");

        var boldFace = catalog.ResolveTypeface("Arial", bold: true, italic: false)!;
        boldFace.FaceName.Should().EndWith("Arial-Bold.ttf");
        boldFace.StyleSimulations.Should().Be(XStyleSimulations.None);

        var italic = catalog.ResolveTypeface("Arial", bold: false, italic: true)!;
        italic.FaceName.Should().EndWith("Arial-Regular.ttf");
        italic.StyleSimulations.Should().Be(XStyleSimulations.ItalicSimulation, "der fehlende Schnitt wird nachgebildet");

        var boldItalic = catalog.ResolveTypeface("Arial", bold: true, italic: true)!;
        boldItalic.FaceName.Should().EndWith("Arial-Bold.ttf");
        boldItalic.StyleSimulations.Should().Be(XStyleSimulations.ItalicSimulation);

        catalog.ResolveTypeface("Unbekannt", bold: false, italic: false)!.FaceName.Should().EndWith("Arial-Regular.ttf");
        catalog.GetFont(boldFace.FaceName).Should().NotBeNullOrEmpty();
        catalog.GetFont(Path.Combine(_directory, "fehlt.ttf")).Should().BeNull();
    }

    [Fact]
    public void Ohne_jede_Schrift_meldet_der_Druck_einen_verstaendlichen_Fehler()
    {
        var catalog = new PrintFontCatalog(includeSystemFonts: false, _directory, Path.Combine(_directory, "fehlt"), "");

        catalog.Families.Should().BeEmpty();
        catalog.ResolveTypeface("Arial", bold: false, italic: false).Should().BeNull();
        catalog.Invoking(value => value.ResolveFamily("Arial"))
            .Should().Throw<PrintDocumentException>().WithMessage("*Helios:Printing:FontDirectory*");
    }

    [Fact]
    public void Dateien_die_keine_Schrift_sind_werden_uebergangen()
    {
        var path = Path.Combine(_directory, "leer.ttf");
        File.WriteAllBytes(path, [0, 1, 0, 0, 0, 0xFF]);

        FontFileReader.TryRead(path).Should().BeNull();
        FontFileReader.TryRead(Path.Combine(_directory, "fehlt.ttf")).Should().BeNull();
    }

    [Fact]
    public void Schriftdatei_nennt_Familie_und_Schnitt()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbi.ttf");
        if (!File.Exists(path))
        {
            return;
        }

        var face = FontFileReader.TryRead(path)!;
        face.Family.Should().Be("Arial");
        face.Bold.Should().BeTrue();
        face.Italic.Should().BeTrue();
    }
}
