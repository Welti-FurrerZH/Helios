using System.Text;
using FluentAssertions;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>Vergleich zweier Dateien für die Vergleichsläufe V1 bis V3 (Entwurf 7.3).</summary>
public sealed class CanonicalXmlTests
{
    [Fact]
    public void Reihenfolge_der_Attribute_und_Leerraum_zaehlen_nicht()
    {
        var expected = Bytes("<IMPORT a=\"1\" b=\"2\">\r\n  <ORDER ORDER_ID=\"x\" NOTES=\"n\" />\r\n</IMPORT>");
        var actual = Bytes("<IMPORT b=\"2\" a=\"1\"><ORDER NOTES=\"n\" ORDER_ID=\"x\"/></IMPORT>");

        CanonicalXml.Compare(expected, actual, XmlCompareOptions.Default).Should().BeEmpty();
        CanonicalXml.Compare(expected, actual, new XmlCompareOptions { CompareBytes = true })
            .Should().ContainSingle().Which.Kind.Should().Be(XmlDifferenceKind.BytesDiffer);
    }

    [Fact]
    public void Abweichungen_nennen_nur_Namen_und_Nummern_die_Werte_nur_auf_Wunsch()
    {
        var expected = Bytes("<IMPORT><ORDER ORDER_ID=\"x\" NOTES=\"Herr Muster\" MAIL=\"m\" /><POSITION POS_ID=\"1\" /></IMPORT>");
        var actual = Bytes("<IMPORT><ORDER ORDER_ID=\"x\" NOTES=\"Frau Beispiel\" SIGNATURE=\"\" /></IMPORT>");

        var differences = CanonicalXml.Compare(expected, actual, XmlCompareOptions.Default);

        differences.Should().BeEquivalentTo([
            new XmlDifference(XmlDifferenceKind.DifferentValue, "IMPORT/ORDER[1]", "NOTES", "Herr Muster", "Frau Beispiel"),
            new XmlDifference(XmlDifferenceKind.MissingAttribute, "IMPORT/ORDER[1]", "MAIL", "m", null),
            new XmlDifference(XmlDifferenceKind.ExtraAttribute, "IMPORT/ORDER[1]", "SIGNATURE", null, ""),
            new XmlDifference(XmlDifferenceKind.MissingElement, "IMPORT/POSITION[1]", ""),
        ]);
        differences.Select(difference => difference.WithoutValues()).Should().AllSatisfy(difference =>
        {
            difference.ExpectedValue.Should().BeNull();
            difference.ActualValue.Should().BeNull();
        });
    }

    [Fact]
    public void V2_Listen_als_Menge_ueber_den_Schluessel_und_ignorierte_Attribute()
    {
        var expected = Bytes("<IMPORT password=\"alt\"><USER USER_ID=\"1\" PW=\"1\" LASTNAME=\"A\" /><USER USER_ID=\"2\" PW=\"2\" LASTNAME=\"B\" /></IMPORT>");
        var actual = Bytes("<IMPORT password=\"\"><USER USER_ID=\"2\" PW=\"\" LASTNAME=\"B\" /><USER USER_ID=\"1\" PW=\"\" LASTNAME=\"A\" /><USER USER_ID=\"3\" PW=\"\" LASTNAME=\"C\" /></IMPORT>");
        var options = new XmlCompareOptions
        {
            IgnoredNames = new HashSet<string>(StringComparer.Ordinal) { "PW", "password" },
            KeyNames = new Dictionary<string, string>(StringComparer.Ordinal) { ["USER"] = "USER_ID" },
        };

        var differences = CanonicalXml.Compare(expected, actual, options);

        differences.Should().ContainSingle().Which.Should().Be(new XmlDifference(XmlDifferenceKind.ExtraElement, "IMPORT/USER[+1]", "USER_ID"));
    }

    [Fact]
    public void Artikelliste_vergleicht_den_Text_der_Kindelemente()
    {
        var expected = ImportXmlWriter.WriteItems(TabletSamples.Items());
        var actual = ImportXmlWriter.WriteItems([TabletSamples.Items()[0], TabletSamples.Items()[1] with { Unit = "Rolle" }]);
        var options = new XmlCompareOptions { KeyNames = new Dictionary<string, string> { ["Artikelstamm"] = "ExtKeyArtikel" } };

        CanonicalXml.Compare(expected, actual, options).Should().ContainSingle()
            .Which.Should().Be(new XmlDifference(XmlDifferenceKind.DifferentValue, "DocumentElement/Artikelstamm[2]", "Mengeneinheit", "kg", "Rolle"));
    }

    [Fact]
    public void Unlesbare_Datei_und_andere_Wurzel()
    {
        CanonicalXml.Compare(Bytes("<A/>"), Bytes("kaputt"), XmlCompareOptions.Default).Single().Kind.Should().Be(XmlDifferenceKind.Unreadable);
        CanonicalXml.Compare(Bytes("<A/>"), Bytes("<B/>"), XmlCompareOptions.Default).Single().Kind.Should().Be(XmlDifferenceKind.RootDiffers);
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
}
