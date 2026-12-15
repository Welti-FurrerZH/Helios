using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Items;

namespace Helios.Modules.Warehouse.Tests.Wms.Items;

/// <summary>Texte je Sprache (Kern 3.4) und Erkennung des Bildformats (WR-16).</summary>
public sealed class WmsItemHelperTests
{
    [Fact]
    public void Texte_lesen_Deutsch_aus_dem_Feld_die_Fremdsprachen_aus_dem_JSON()
    {
        const string json = """{"fr":{"Name":"Chaise","Description":"Bois"},"en":{"Name":"Chair"}}""";

        var name = WmsItemTexts.Read("Stuhl", json, WmsItemTexts.NameField);
        var description = WmsItemTexts.Read("Holz", json, WmsItemTexts.DescriptionField);

        name.Should().Be(new WmsTexts("Stuhl", "Chair", "Chaise", string.Empty));
        description.Should().Be(new WmsTexts("Holz", string.Empty, "Bois", string.Empty));
        WmsItemTexts.Read("Stuhl", "kein json", WmsItemTexts.NameField).Should().Be(new WmsTexts("Stuhl", string.Empty, string.Empty, string.Empty));
    }

    [Fact]
    public void Texte_schreiben_behaelt_andere_Felder_und_Italienisch_ohne_Angabe()
    {
        const string json = """{"it":{"Name":"Sedia"},"fr":{"Description":"Bois"}}""";

        var written = WmsItemTexts.Write(json, WmsItemTexts.NameField, new WmsTexts("Stuhl", " Chair ", "Chaise"));

        WmsItemTexts.Read("Stuhl", written, WmsItemTexts.NameField).Should().Be(new WmsTexts("Stuhl", "Chair", "Chaise", "Sedia"));
        WmsItemTexts.Read("Holz", written, WmsItemTexts.DescriptionField).Fr.Should().Be("Bois");
    }

    [Fact]
    public void Leere_Texte_entfallen_und_ohne_Inhalt_bleibt_null()
    {
        const string json = """{"en":{"Name":"Chair"}}""";

        WmsItemTexts.Write(json, WmsItemTexts.NameField, new WmsTexts("Stuhl", string.Empty, string.Empty, string.Empty)).Should().BeNull();
        WmsItemTexts.Write(null, WmsItemTexts.NameField, new WmsTexts("Stuhl", " ", string.Empty)).Should().BeNull();
    }

    [Fact]
    public void Bildformat_wird_an_den_ersten_Bytes_erkannt()
    {
        WmsPictureFormat.Detect([0xFF, 0xD8, 0xFF, 0xE0, 0x00]).Should().Be(WmsPictureFormat.Jpeg);
        WmsPictureFormat.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]).Should().Be(WmsPictureFormat.Png);
        WmsPictureFormat.Detect("GIF89a----"u8).Should().Be(WmsPictureFormat.Gif);
        WmsPictureFormat.Detect("GIF87a----"u8).Should().Be(WmsPictureFormat.Gif);
        WmsPictureFormat.Detect([.. "BM"u8, .. new byte[30]]).Should().Be(WmsPictureFormat.Bmp);
    }

    [Fact]
    public void Kein_Bild_wird_nicht_erkannt()
    {
        WmsPictureFormat.Detect("<html><script>"u8).Should().BeNull();
        WmsPictureFormat.Detect("BM"u8).Should().BeNull("ein BMP hat einen Kopf von mindestens 26 Byte");
        WmsPictureFormat.Detect([]).Should().BeNull();
        WmsPictureFormat.Detect("%PDF-1.7"u8).Should().BeNull();
    }
}
