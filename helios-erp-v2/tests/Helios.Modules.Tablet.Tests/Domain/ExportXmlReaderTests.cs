using System.Text;
using FluentAssertions;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>Lesen der Rückdatei (Entwurf 2.6; Form nach der Erhebung: UTF-8 mit Kennung, CR LF).</summary>
public sealed class ExportXmlReaderTests
{
    private static readonly string _signature = Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
    private static readonly string _pdf = Convert.ToBase64String([.. "%PDF-1.4 "u8.ToArray(), .. new byte[80]]);

    [Fact]
    public void Liest_ORDER_POSITION_und_INFO_mit_Kennung_am_Dateianfang()
    {
        var bytes = TabletSamples.ReturnFile(
            $"  <ORDER ORDER_ID=\"300-00017-A2\" SIGNER=\"Kunde\" SIGNATURE=\"{_signature}\" SIGNER2=\"Zweiter\" SIGNATURE2=\"{_signature}\" FREE1=\"07:00:00\" FREE2=\"16:35:00\" />\r\n"
            + "  <POSITION ORDER_ID=\"300-00017-A2\" POSTYPE_ID=\"2\" POS_ID=\"3\" ITEM_ID=\"55503\" DESCRIPTION2=\"123456\" QUANTITY_REAL=\"8.917\" QUANTITY_GET=\"0.5\" FREE1=\"07:00:00\" FREE2=\"16:35:00\" />\r\n"
            + "  <POSITION ORDER_ID=\"300-00017-A2\" POSTYPE_ID=\"1\" POS_ID=\"\" ITEM_ID=\"901\" DESCRIPTION2=\"\" QUANTITY_REAL=\"3\" QUANTITY_GET=\"\" FREE1=\"\" FREE2=\"\" />\r\n"
            + "  <INFO ORDER_ID=\"300-00017-A2\" INFOTYPE_ID=\"3\" DESCRIPTION1=\"Alles gut\" DESCRIPTION2=\"\" />\r\n"
            + $"  <INFO ORDER_ID=\"300-00017-A2\" INFOTYPE_ID=\"5\" DESCRIPTION1=\"Rapport.pdf\" DESCRIPTION2=\"{_pdf}\" />\r\n"
            + "  <INFO ORDER_ID=\"300-00017-A2\" INFOTYPE_ID=\"5\" DESCRIPTION1=\"Bemerkung\" DESCRIPTION2=\"123456\" />");

        var result = ExportXmlReader.Read(bytes);

        result.IsSuccess.Should().BeTrue(result.Error);
        var message = result.Value;
        message.CompanyId.Should().Be(10_000_001u);
        message.OrderId.Should().Be("300-00017-A2");
        message.Signer.Should().Be("Kunde");
        message.Signature.Should().StartWith([0xFF, 0xD8]);
        message.Signer2.Should().Be("Zweiter");
        message.WorkStart.Should().Be(new TimeOnly(7, 0));
        message.WorkEnd.Should().Be(new TimeOnly(16, 35));
        message.RiskAnalysis.Should().BeNull();
        message.Positions.Should().HaveCount(2);
        message.Positions[0].Should().BeEquivalentTo(new TabletReturnPosition(2, 3, "55503", "123456", 8.917m, 0.5m, new TimeOnly(7, 0), new TimeOnly(16, 35), []));
        message.Positions[1].PosId.Should().BeNull();
        message.Positions[1].BreakHours.Should().BeNull();
        message.Infos.Select(info => info.InfoType).Should().Equal(3, 5, 5);
        message.Infos[1].File.Should().NotBeNull();
        message.Infos[1].Text.Should().BeNull("ein Anhang steht nie als Text");
        message.Infos[2].File.Should().BeNull();
        message.Infos[2].Text.Should().Be("123456");
        message.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void XF10_Komma_und_Zeit_ueber_Mitternacht_ergeben_Werte_mit_Warnung()
    {
        var bytes = TabletSamples.ReturnFile(
            "<ORDER ORDER_ID=\"300-00017-A2\" SIGNER=\"\" SIGNATURE=\"\" FREE1=\"20:00:00\" FREE2=\"1.00:00:00\" />"
            + "<POSITION ORDER_ID=\"300-00017-A2\" POSTYPE_ID=\"2\" POS_ID=\"3\" ITEM_ID=\"55503\" DESCRIPTION2=\"123456\" QUANTITY_REAL=\"3,5\" QUANTITY_GET=\"x\" FREE1=\"20:00:00\" FREE2=\"1.00:00:00\" />");

        var message = ExportXmlReader.Read(bytes).Value;

        message.WorkEnd.Should().Be(new TimeOnly(23, 59, 59));
        message.Warnings.Should().Contain(TabletRules.ReturnTimeCapped);
        message.Positions[0].Quantity.Should().Be(3.5m);
        message.Positions[0].BreakHours.Should().BeNull();
        message.Positions[0].Warnings.Should().BeEquivalentTo([TabletRules.ReturnNumberUnreadable, TabletRules.ReturnTimeCapped]);
        message.Signature.Should().BeNull("XF-13: ohne Unterschrift wird nichts gespeichert");
        message.Signer2.Should().BeNull();
    }

    [Fact]
    public void XF12_Nicht_gestempelt_ergibt_keine_Zeiten()
    {
        var bytes = TabletSamples.ReturnFile(
            "<ORDER ORDER_ID=\"300-00017-A2\" SIGNER=\"\" SIGNATURE=\"\" FREE1=\"07:00:00\" FREE2=\"16:00:00\" />"
            + "<POSITION ORDER_ID=\"300-00017-A2\" POSTYPE_ID=\"2\" POS_ID=\"3\" ITEM_ID=\"55503\" DESCRIPTION2=\"123456\" QUANTITY_REAL=\"8\" QUANTITY_GET=\"\" FREE1=\"23:55:00\" FREE2=\"00:00:00\" />");

        var position = ExportXmlReader.Read(bytes).Value.Positions[0];

        position.TimeFrom.Should().BeNull();
        position.TimeTo.Should().BeNull();
        position.Quantity.Should().Be(8m);
    }

    [Fact]
    public void Elemente_einer_anderen_Kennung_werden_mit_Warnung_uebergangen()
    {
        var bytes = TabletSamples.ReturnFile(
            "<ORDER ORDER_ID=\"300-00017-A2\" SIGNER=\"\" SIGNATURE=\"\" FREE1=\"07:00:00\" FREE2=\"16:00:00\" />"
            + "<POSITION ORDER_ID=\"300-00099-A1\" POSTYPE_ID=\"1\" POS_ID=\"1\" ITEM_ID=\"901\" DESCRIPTION2=\"\" QUANTITY_REAL=\"1\" QUANTITY_GET=\"\" FREE1=\"\" FREE2=\"\" />");

        var message = ExportXmlReader.Read(bytes).Value;

        message.Positions.Should().BeEmpty();
        message.Warnings.Should().Contain(TabletRules.ReturnOrderMismatch);
    }

    [Theory]
    [InlineData("<IMPORT comp_id=\"1\"><ORDER ORDER_ID=\"300-00017-A2\" /></IMPORT>")]
    [InlineData("<EXPORT version=\"1\"><ORDER ORDER_ID=\"300-00017-A2\" /></EXPORT>")]
    [InlineData("<EXPORT comp_id=\"1\" version=\"1\"></EXPORT>")]
    [InlineData("<EXPORT comp_id=\"1\" version=\"1\"><ORDER ORDER_ID=\"..\\x\" /></EXPORT>")]
    [InlineData("<EXPORT comp_id=\"1\" version=\"1\"><ORDER ORDER_ID=\"300-00017-A2\" /><ORDER ORDER_ID=\"300-00017-A2\" /></EXPORT>")]
    [InlineData("kein xml")]
    public void Unlesbare_Rueckdateien_scheitern_mit_Regelname(string text)
    {
        var result = ExportXmlReader.Read(Encoding.UTF8.GetBytes(text));

        result.IsFailed.Should().BeTrue();
        result.Rule.Should().Be(TabletRules.ReturnUnreadable);
        result.Error.Should().NotContain("300-00017");
    }

    [Fact]
    public void XML_wird_ohne_DTD_und_ohne_externe_Entitaeten_gelesen()
    {
        var text = "<?xml version=\"1.0\"?><!DOCTYPE EXPORT [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]>"
            + "<EXPORT comp_id=\"1\" version=\"1\"><ORDER ORDER_ID=\"300-00017-A2\" SIGNER=\"&x;\" /></EXPORT>";

        var result = ExportXmlReader.Read(Encoding.UTF8.GetBytes(text));

        result.IsFailed.Should().BeTrue();
        result.Rule.Should().Be(TabletRules.ReturnUnreadable);
    }

    [Fact]
    public void Leere_Datei_ist_unlesbar() =>
        ExportXmlReader.Read(ReadOnlyMemory<byte>.Empty).Rule.Should().Be(TabletRules.ReturnUnreadable);
}
