using System.Text;
using FluentAssertions;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Notes;
using Helios.Modules.Tablet.Domain.Outbound;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>Reine Funktionen aus Entwurf 4.8 ausser Schreiber und Planer.</summary>
public sealed class FormatFunctionTests
{
    [Theory]
    [InlineData(30000001, 1, "300-00001-A1")]
    [InlineData(30052648, 181, "300-52648-A181")]
    [InlineData(330012345, 7, "330-012345-A7")]
    public void ExternalOrderId_wird_wie_udf_ORDE_FormatOrderNo_gebildet(int orderNumber, int taskNumber, string expected)
    {
        ExternalOrderId.Format(orderNumber, taskNumber).Should().Be(expected);
        ExternalOrderId.TryParse(expected, out var order, out var task).Should().BeTrue();
        order.Should().Be(orderNumber);
        task.Should().Be(taskNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("300-00001")]
    [InlineData("300-00001-AB1")]
    [InlineData("300-00001-A1x")]
    [InlineData("3000-0001-A1")]
    [InlineData("300-00001-A1\n")]
    [InlineData("300-0000\x0661-A1")]
    [InlineData("A00-00001-A1")]
    public void XR18_ExternalOrderId_verlangt_die_ganze_Form(string? value)
    {
        ExternalOrderId.TryParse(value, out var order, out var task).Should().BeFalse();
        order.Should().Be(0);
        task.Should().Be(0);
    }

    [Theory]
    [InlineData("1.5", 1.5)]
    [InlineData("1,5", 1.5)]
    [InlineData(" 2 ", 2)]
    [InlineData("-0.25", -0.25)]
    [InlineData("7.333", 7.333)]
    public void XF10_Zahlen_mit_Punkt_oder_Komma(string text, double expected)
    {
        TabletNumbers.TryParseDecimal(text, out var value).Should().BeTrue();
        value.Should().Be((decimal)expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.234,5")]
    [InlineData("1.2.3")]
    [InlineData("abc")]
    public void XF10_Unlesbare_Zahlen_werden_erkannt(string? text) =>
        TabletNumbers.TryParseDecimal(text, out _).Should().BeFalse();

    [Fact]
    public void XF10_Zeiten_hh_mm_ss_und_ab_Mitternacht_23_59_59_mit_Meldung()
    {
        TabletNumbers.TryParseTime("07:35:00", out var time, out var capped).Should().BeTrue();
        time.Should().Be(new TimeOnly(7, 35));
        capped.Should().BeFalse();

        TabletNumbers.TryParseTime("1.00:00:00", out time, out capped).Should().BeTrue();
        time.Should().Be(new TimeOnly(23, 59, 59));
        capped.Should().BeTrue();

        TabletNumbers.TryParseTime("", out time).Should().BeTrue();
        time.Should().BeNull();
        TabletNumbers.TryParseTime("25:00:00", out _).Should().BeFalse();
    }

    [Fact]
    public void XF12_Paar_23_55_und_00_00_gilt_als_keine_Zeit()
    {
        TabletNumbers.IsNoStampPair(new TimeOnly(23, 55), new TimeOnly(0, 0)).Should().BeTrue();
        TabletNumbers.IsNoStampPair(new TimeOnly(23, 55), new TimeOnly(0, 5)).Should().BeFalse();
        TabletNumbers.IsNoStampPair(null, null).Should().BeFalse();
    }

    [Fact]
    public void XF18_Dateityp_aus_den_Bytes()
    {
        AttachmentSniffer.Detect("%PDF-1.7"u8).Should().Be((".pdf", "application/pdf"));
        AttachmentSniffer.Detect([0xFF, 0xD8, 0xFF, 0xE0]).Should().Be((".jpg", "image/jpeg"));
        AttachmentSniffer.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]).Should().Be((".png", "image/png"));
        AttachmentSniffer.Detect([0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', 0, 0, 0, 0]).Should().Be((".mp4", "video/mp4"));
        AttachmentSniffer.Detect("hallo"u8).Should().Be((".bin", "application/octet-stream"));
    }

    [Fact]
    public void XR20_Auftragstext_wie_MakeOrderNotes()
    {
        var input = new TabletOrderNotesInput(
            "4711",
            "300-00017-A2",
            "1 LKW",
            "2 Packer",
            new TabletNotesPerson("Sachbearbeiterin", "044 000 00 00"),
            TabletNotesPerson.None,
            "Muster, Hans (12345)",
            new TabletNotesPerson("Kontakt", "079 000 00 00"),
            "Ref-1",
            "20 m3",
            new DateOnly(2026, 11, 26),
            new TimeOnly(7, 0),
            new TimeOnly(16, 30),
            new TimeOnly(8, 0),
            0.5m,
            [
                new TabletNotesAddress(1, "8000", "Zürich", "Bahnhofstrasse 1", "", "Muster", "Hans", "", "3. OG", "", "", "044"),
                new TabletNotesAddress(2, "3000", "Bern", "Bundesplatz 3", "", "", "", "Firma AG", "", "", "", ""),
            ],
            "Decken",
            "",
            "",
            "",
            "Bücher",
            [new TabletNotesItem("Umzugskarton", 12m), new TabletNotesItem("Klebeband", 0m)]);

        var notes = OrderNotesComposer.Compose(input);

        const string Sep = OrderNotesComposer.Separator;
        notes.Should().StartWith("Dossier-Nr.: 4711\r\nAuftrags-Nr.: 300-00017-A2\r\nFahrzeuge: 1 LKW\r\nMitarbeiter: 2 Packer\r\nSachbearbeiter: Sachbearbeiterin / 044 000 00 00\r\nBerater:  / \r\n");
        notes.Should().Contain("Transportgut: 20 m3\r\n" + Sep + "Ausführungsdatum: Donnerstag, 26. November 2026\r\nZeit Depot: 07:00 Kunden Zeit: 08:00\r\nDauer ca: 9.0 Std." + Sep + Sep);
        notes.Should().Contain("L1:  8000 Zürich Bahnhofstrasse 1 Muster Hans 3. OG 044" + Sep + "A2:  3000 Bern Bundesplatz 3 Firma AG" + Sep + Sep);
        notes.Should().Contain("Hilfsmaterial: Decken" + Sep + "Verpacken: Bücher" + Sep + Sep);
        notes.Should().EndWith("Umzugskarton, Menge: 12.0" + Sep + "Klebeband" + Sep);
        notes.Should().NotContain("Instruktionen").And.NotContain("Schwercolis").And.NotContain("Montage");
    }

    [Fact]
    public void Dauer_ueber_Mitternacht_und_ohne_Zeiten()
    {
        OrderNotesComposer.Duration(new TimeOnly(22, 0), new TimeOnly(2, 0), 0m).Should().Be(4m);
        OrderNotesComposer.Duration(null, new TimeOnly(2, 0), 0m).Should().Be(0m);
        OrderNotesComposer.Duration(new TimeOnly(8, 0), new TimeOnly(9, 0), 3m).Should().Be(0m);
    }

    [Fact]
    public void PRINCIPAL_NAME2_traegt_die_Zeit_nur_wenn_es_eine_gibt()
    {
        OrderFileMapping.PrincipalName2("4711", new TimeOnly(8, 5)).Should().Be("4711 Zeit: 08:05");
        OrderFileMapping.PrincipalName2("4711", null).Should().Be("4711").And.NotContain("Zeit:");
        OrderFileMapping.PrincipalName1("Muster", "Hans", "12345", true).Should().Be("nicht Fix, Muster, Hans (12345)");
    }

    [Fact]
    public void Vertragsart_und_Personaltyp()
    {
        VehicleFileMapping.ContractKind(false, false, 99999).Should().Be("Partner");
        VehicleFileMapping.ContractKind(false, false, 17).Should().Be("Intern");
        VehicleFileMapping.ContractKind(true, true, 4).Should().Be("Agentur-intern");
        VehicleFileMapping.ContractKind(true, false, 4).Should().Be("Agentur");
        UserFileMapping.CommissionBase(false, false, "Festangestellter").Should().Be("Festangestellter");
        UserFileMapping.CommissionBase(true, true, null).Should().Be("Agentur-intern");
    }

    [Fact]
    public void Abholung_Dateien_ohne_Namensform_sind_abgeholt()
    {
        var written = new DateTime(2026, 11, 26, 18, 0, 0, DateTimeKind.Utc);
        var now = written.AddMinutes(5);
        IReadOnlyList<TabletFolderEntry> folder = [Entry("Import_1_20.xml"), Entry("Userlist_1_2.xml.tmp")];

        OutboundFileState.Evaluate("Import_1_2.xml", folder, written, now, 30).Should().Be(TabletOutboundFileStates.PickedUp);
    }

    [Fact]
    public void Abholung_junge_Datei_bleibt_geschrieben_alte_oder_retry_haengt()
    {
        var written = new DateTime(2026, 11, 26, 18, 0, 0, DateTimeKind.Utc);

        OutboundFileState.Evaluate("Import_1_2.xml", [Entry("Import_1_2.xml.imp")], written, written.AddMinutes(10), 30)
            .Should().Be(TabletOutboundFileStates.Written);
        OutboundFileState.Evaluate("Import_1_2.xml", [Entry("Import_1_2.xml")], written, written.AddMinutes(30), 30)
            .Should().Be(TabletOutboundFileStates.Stuck);
        OutboundFileState.Evaluate("Import_1_2.xml", [Entry("Import_1_2retryretry.xml")], written, written.AddMinutes(2), 30)
            .Should().Be(TabletOutboundFileStates.Stuck);
        OutboundFileState.FindForms("Import_1_2.xml", [Entry("IMPORT_1_2RETRY.XML.IMP"), Entry("Import_1_2x.xml")])
            .Select(entry => entry.Name).Should().Equal("IMPORT_1_2RETRY.XML.IMP");
    }

    [Fact]
    public void Fremder_Schreiber_im_Ordner_wird_erkannt()
    {
        IReadOnlyCollection<string> own = ["Import_1_2.xml"];

        OutboundFileState.IsForeign(Entry("Import_1_2retry.xml"), own).Should().BeFalse();
        OutboundFileState.IsForeign(Entry("Import_1_111033.xml"), own).Should().BeTrue();
        OutboundFileState.IsForeign(Entry("Import_1_3.xml.imp"), own).Should().BeTrue();
        OutboundFileState.IsForeign(Entry("Import_1_3.tmp"), own).Should().BeFalse();
    }

    [Fact]
    public void Text_Kuerzung_trennt_keine_Ersatzzeichen_und_entfernt_einzelne()
    {
        var emoji = "ab\xD83D\xDE00";
        TabletText.Truncate(emoji, 3).Should().Be("ab");
        TabletText.RemoveInvalidXmlChars("a\xD83Db").Should().Be("ab");
        TabletText.RemoveInvalidXmlChars(emoji).Should().Be(emoji);
        TabletText.Decimal(12.50m).Should().Be("12.5");
        TabletText.Decimal(0.000m).Should().Be("0");
    }

    [Fact]
    public void TabletResult_ohne_Wert_meldet_den_Regelnamen()
    {
        var failed = TabletResult<int>.Fail(TabletRules.FormatInvalid, "kaputt");

        failed.IsFailed.Should().BeTrue();
        failed.Rule.Should().Be(TabletRules.FormatInvalid);
        failed.Errors.Should().Equal("kaputt");
        FluentActions.Invoking(() => failed.Value).Should().Throw<InvalidOperationException>();
        default(TabletResult<int>).IsSuccess.Should().BeFalse();
        Encoding.UTF8.GetByteCount(TabletRules.ReturnUnreadable).Should().BeGreaterThan(0);
    }

    private static TabletFolderEntry Entry(string name) => new(name, new DateTime(2026, 11, 26, 18, 0, 0, DateTimeKind.Utc), 100);
}
