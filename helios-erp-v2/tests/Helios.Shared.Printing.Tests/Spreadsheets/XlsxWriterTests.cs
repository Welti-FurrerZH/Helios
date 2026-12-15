using System.Diagnostics;
using System.Xml.Linq;
using FluentAssertions;
using Helios.Shared.Application.Spreadsheets;
using Helios.Shared.Printing.Spreadsheets;

namespace Helios.Shared.Printing.Tests.Spreadsheets;

/// <summary>Excel-Schreiber: Paket, Blätter, Zellarten, Formate, Grenzen und Zeit.</summary>
public sealed class XlsxWriterTests
{
    private static readonly XlsxWriter Writer = new();

    private static readonly SpreadsheetColumn[] Columns =
    [
        new("Artikel", SpreadsheetValueKind.Text, 30),
        new("Anzahl", SpreadsheetValueKind.Integer, 10),
        new("Menge", SpreadsheetValueKind.Decimal, 12),
        new("Umschlag", SpreadsheetValueKind.Percent, 10),
        new("Datum", SpreadsheetValueKind.Date, 12),
        new("Zeitpunkt", SpreadsheetValueKind.DateTime, 16),
        new("Seriennummer", SpreadsheetValueKind.Boolean, 0),
    ];

    private static SpreadsheetSheet Sheet(IEnumerable<IReadOnlyList<object?>> rows, string name = "Daten", IReadOnlyList<string>? titles = null) =>
        new(name, titles ?? ["Artikel-Einlagerungen", "Lagerkunde: 4711 Muster AG", "Stand 15.12.2026 10:30"], Columns, rows);

    private static XlsxProbe Write(params SpreadsheetSheet[] sheets) => new(Writer.Write(sheets));

    [Fact]
    public void Datei_ist_ein_Zip_mit_allen_Teilen_und_Inhaltstypen()
    {
        var content = Writer.Write([Sheet([]), Sheet([], "Zweites Blatt")]);

        content.AsSpan(0, 2).ToArray().Should().Equal((byte)'P', (byte)'K');
        using var probe = new XlsxProbe(content);
        probe.EntryNames.Should().BeEquivalentTo(
            "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml",
            "xl/worksheets/sheet1.xml", "xl/worksheets/sheet2.xml");

        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        var overrides = probe.Part("[Content_Types].xml").Root!.Elements(types + "Override")
            .ToDictionary(item => (string)item.Attribute("PartName")!, item => (string)item.Attribute("ContentType")!);
        overrides["/xl/workbook.xml"].Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        overrides["/xl/worksheets/sheet2.xml"].Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        overrides["/xl/styles.xml"].Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");

        probe.Sheets().Should().Equal(("Daten", "xl/worksheets/sheet1.xml"), ("Zweites Blatt", "xl/worksheets/sheet2.xml"));
        probe.Part("_rels/.rels").Root!.Element(XlsxProbe.PackageRelationships + "Relationship")!.Attribute("Target")!.Value
            .Should().Be("xl/workbook.xml");
    }

    [Fact]
    public void Titel_Leerzeile_fetter_fixierter_Kopf_und_Spaltenbreiten()
    {
        using var probe = Write(Sheet([["Stuhl", 3, 1.5m, 12.5m, null, null, true]]));
        var cells = probe.Cells();

        cells["A1"].Value.Should().Be("Artikel-Einlagerungen");
        probe.IsBold(cells["A1"].Style).Should().BeTrue();
        cells["A3"].Value.Should().Be("Stand 15.12.2026 10:30");
        cells.Keys.Should().NotContain(key => key.EndsWith('4') && key.Length == 2, "Zeile 4 bleibt leer");
        cells["A5"].Value.Should().Be("Artikel");
        cells["G5"].Value.Should().Be("Seriennummer");
        probe.IsBold(cells["A5"].Style).Should().BeTrue();
        probe.IsBold(cells["B5"].Style).Should().BeTrue();
        cells["A6"].Value.Should().Be("Stuhl");

        var sheet = probe.Part("xl/worksheets/sheet1.xml").Root!;
        var pane = sheet.Descendants(XlsxProbe.Main + "pane").Single();
        pane.Attribute("ySplit")!.Value.Should().Be("5");
        pane.Attribute("state")!.Value.Should().Be("frozen");
        pane.Attribute("topLeftCell")!.Value.Should().Be("A6");
        var widths = sheet.Descendants(XlsxProbe.Main + "col").Select(col => ((string)col.Attribute("min")!, (string)col.Attribute("width")!)).ToList();
        widths.Should().HaveCount(6, "die Spalte mit Breite 0 behält die Vorgabe");
        widths[0].Should().Be(("1", "30"));
    }

    [Fact]
    public void Ohne_Titel_steht_der_Kopf_in_der_ersten_Zeile()
    {
        using var probe = Write(Sheet([["Tisch"]], titles: []));
        var cells = probe.Cells();

        cells["A1"].Value.Should().Be("Artikel");
        cells["A2"].Value.Should().Be("Tisch");
        probe.Part("xl/worksheets/sheet1.xml").Descendants(XlsxProbe.Main + "pane").Single().Attribute("ySplit")!.Value.Should().Be("1");
    }

    [Fact]
    public void Zellarten_Zahlen_als_Zahl_Datum_als_Datum()
    {
        var row = new object?[]
        {
            "Schrank", 1234, 1234.5m, 12.5m, new DateOnly(2000, 1, 1), new DateTime(2000, 1, 1, 12, 0, 0), false,
        };
        using var probe = Write(Sheet([row], titles: []));
        var cells = probe.Cells();

        cells["A2"].Type.Should().Be("inlineStr");
        cells["B2"].Type.Should().BeNull();
        cells["B2"].Value.Should().Be("1234");
        probe.NumberFormat(cells["B2"].Style).Should().Be("#1", "ganze Zahl ohne Tausendertrennung");
        cells["C2"].Number.Should().Be(1234.5);
        probe.NumberFormat(cells["C2"].Style).Should().Be("#4", "#,##0.00 – im Schweizer Excel 1'234.50");
        cells["D2"].Number.Should().Be(0.125, "Prozent stehen als Anteil");
        probe.NumberFormat(cells["D2"].Style).Should().Be("0.00 %");
        cells["E2"].Number.Should().Be(36526, "1.1.2000 ist in Excel der Tag 36'526");
        probe.NumberFormat(cells["E2"].Style).Should().Be(@"dd\.mm\.yyyy");
        cells["F2"].Number.Should().Be(36526.5);
        probe.NumberFormat(cells["F2"].Style).Should().Be(@"dd\.mm\.yyyy\ hh:mm");
        cells["G2"].Type.Should().Be("b");
        cells["G2"].Value.Should().Be("0");
        probe.NumberFormat(cells["A2"].Style).Should().Be("#0");
    }

    [Fact]
    public void Weitere_Werte_leere_Zellen_und_Zahlen_in_Textspalten()
    {
        var row = new object?[] { 42L, (short)7, 3.25d, 0.5f, DateTime.Parse("2026-12-15T08:15:00", System.Globalization.CultureInfo.InvariantCulture), new DateOnly(1899, 12, 31), Guid.Empty };
        using var probe = Write(Sheet([row, [null, double.NaN, null, double.PositiveInfinity], []], titles: []));
        var cells = probe.Cells();

        cells["A2"].Value.Should().Be("42");
        probe.NumberFormat(cells["A2"].Style).Should().Be("#0", "Zahl in einer Textspalte ohne Format");
        cells["B2"].Value.Should().Be("7");
        cells["C2"].Number.Should().Be(3.25);
        cells["D2"].Number.Should().Be(0.005, "0.5 Prozent");
        probe.NumberFormat(cells["E2"].Style).Should().Be(@"dd\.mm\.yyyy", "ein Zeitpunkt in einer Datumsspalte zeigt das Datum");
        cells["E2"].Number.Should().BeApproximately(46371.34375, 1e-9);
        cells["F2"].Type.Should().Be("inlineStr", "vor dem 1. März 1900 stimmen die Datumszahlen von Excel nicht");
        cells["F2"].Value.Should().Be("31.12.1899 00:00");
        cells["G2"].Value.Should().Be(Guid.Empty.ToString());
        cells.Keys.Should().NotContain(["A3", "B3", "C3", "D3"], "leere Werte, keine Zahl und Unendlich bleiben leer");
    }

    /// <summary>Datumszahl von Excel für eine Ortszeit.</summary>
    private static double Serial(int year, int month, int day, int hour, int minute) =>
        (new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified) - new DateTime(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified)).TotalDays;

    [Fact]
    public void Zeitpunkte_stehen_in_Schweizer_Ortszeit_mit_Sommer_und_Winterzeit()
    {
        // Aus PostgreSQL kommen Zeitpunkte mit Offset 0 (UTC). Juli: Sommerzeit (+2 h), Dezember: Winterzeit (+1 h);
        // am 29.03.2026 um 01:00 UTC beginnt die Sommerzeit.
        var summer = new DateTimeOffset(2026, 7, 15, 22, 30, 0, TimeSpan.Zero);
        var winter = new DateTime(2026, 12, 15, 23, 15, 0, DateTimeKind.Utc);
        IReadOnlyList<object?>[] rows =
        [
            [null, null, null, null, summer, summer],
            [null, null, null, null, winter, winter],
            [null, null, null, null, null, new DateTime(2026, 3, 29, 0, 30, 0, DateTimeKind.Utc)],
            [null, null, null, null, null, new DateTime(2026, 3, 29, 1, 30, 0, DateTimeKind.Utc)],
            [null, null, null, null, null, new DateTimeOffset(2026, 7, 16, 0, 30, 0, TimeSpan.FromHours(2))],
            [null, null, null, null, null, summer.LocalDateTime],
            [null, null, null, null, new DateOnly(2026, 7, 15), new DateTime(2026, 7, 15, 22, 30, 0, DateTimeKind.Unspecified)],
        ];

        using var probe = Write(Sheet(rows, titles: []));
        var cells = probe.Cells();

        cells["F2"].Number.Should().BeApproximately(Serial(2026, 7, 16, 0, 30), 1e-9, "22:30 UTC im Sommer ist 00:30 Uhr am Folgetag");
        cells["E2"].Number.Should().BeApproximately(Serial(2026, 7, 16, 0, 30), 1e-9);
        Math.Floor(cells["E2"].Number).Should().Be(Serial(2026, 7, 16, 0, 0), "die Datumsspalte zeigt den 16.07.2026, nicht den Vortag");
        probe.NumberFormat(cells["E2"].Style).Should().Be(@"dd\.mm\.yyyy");
        cells["F3"].Number.Should().BeApproximately(Serial(2026, 12, 16, 0, 15), 1e-9, "im Winter eine Stunde");
        Math.Floor(cells["E3"].Number).Should().Be(Serial(2026, 12, 16, 0, 0));
        cells["F4"].Number.Should().BeApproximately(Serial(2026, 3, 29, 1, 30), 1e-9, "vor dem Wechsel noch Winterzeit");
        cells["F5"].Number.Should().BeApproximately(Serial(2026, 3, 29, 3, 30), 1e-9, "nach dem Wechsel Sommerzeit");
        cells["F6"].Number.Should().BeApproximately(Serial(2026, 7, 16, 0, 30), 1e-9, "ein anderer Offset zählt als derselbe Zeitpunkt");
        cells["F7"].Number.Should().BeApproximately(Serial(2026, 7, 16, 0, 30), 1e-9, "Ortszeit des Servers wird umgerechnet");
        cells["E8"].Number.Should().Be(Serial(2026, 7, 15, 0, 0), "ein Datum bleibt, wie es ist");
        cells["F8"].Number.Should().BeApproximately(Serial(2026, 7, 15, 22, 30), 1e-9, "ohne Angabe der Zone steht die Zeit, wie sie ist");
    }

    [Fact]
    public void Text_wird_fuer_XML_und_Excel_bereinigt()
    {
        var row = new object?[] { "A\x0001B\r\nC _x0041_ \xD800", };
        using var probe = Write(Sheet([row, ["  eingerückt"], [new string('x', 40_000)]], titles: []));
        var cells = probe.Cells();

        cells["A2"].Value.Should().Be("AB\nC _x005F_x0041_ ");
        cells["A3"].Value.Should().Be("  eingerückt");
        cells["A4"].Value.Should().HaveLength(SpreadsheetFormats.MaxCellTextLength).And.EndWith("…");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ein Name mit mehr als einunddreissig Zeichen")]
    [InlineData("Auswertung: Lager")]
    [InlineData("A/B")]
    [InlineData("'Daten")]
    [InlineData("history")]
    public void Unzulaessiger_Blattname_wird_abgelehnt(string name)
    {
        var act = () => Writer.Write([Sheet([], name)]);

        act.Should().Throw<SpreadsheetException>();
    }

    [Fact]
    public void Weitere_Regeln_werden_mit_Meldung_abgelehnt()
    {
        ((Action)(() => Writer.Write([]))).Should().Throw<SpreadsheetException>().WithMessage("*mindestens ein Blatt*");
        ((Action)(() => Writer.Write([Sheet([]), Sheet([], "DATEN")]))).Should().Throw<SpreadsheetException>().WithMessage("*mehrmals*");
        ((Action)(() => Writer.Write([new SpreadsheetSheet("Daten", [], [], [])]))).Should().Throw<SpreadsheetException>().WithMessage("*keine Spalte*");
        ((Action)(() => Writer.Write([new SpreadsheetSheet("Daten", [], [new("A", (SpreadsheetValueKind)99, 10)], [])])))
            .Should().Throw<SpreadsheetException>().WithMessage("*unbekannte Art*");
        ((Action)(() => Writer.Write([new SpreadsheetSheet("Daten", [], [new("A", SpreadsheetValueKind.Text, 256)], [])])))
            .Should().Throw<SpreadsheetException>().WithMessage("*Breite*");
        ((Action)(() => Writer.Write([new SpreadsheetSheet("Daten", [], [new("A", SpreadsheetValueKind.Text, 10)], [["a", "b"]])])))
            .Should().Throw<SpreadsheetException>().WithMessage("*1. Zeile*2 Zellen*1 Spalten*");
    }

    [Fact]
    public void Mehr_Zeilen_als_Excel_kennt_werden_abgelehnt()
    {
        var titles = Enumerable.Repeat("Titel", SpreadsheetFormats.MaxRowsPerSheet - 2).ToList();

        ((Action)(() => Writer.Write([Sheet([["eine zu viel"]], titles: titles)])))
            .Should().Throw<SpreadsheetException>().WithMessage("*mehr als 1'048'576 Zeilen*");
    }

    [Fact]
    public void Zeilen_werden_einmal_und_erst_beim_Schreiben_gelesen()
    {
        var reads = 0;
        IEnumerable<IReadOnlyList<object?>> Rows()
        {
            reads++;
            yield return ["a"];
            yield return ["b"];
        }

        using var probe = Write(Sheet(Rows(), titles: []));

        reads.Should().Be(1);
        probe.Cells()["A3"].Value.Should().Be("b");
    }

    [Fact]
    public void Hunderttausend_Zeilen_in_weniger_als_fuenf_Sekunden()
    {
        static IEnumerable<IReadOnlyList<object?>> Rows()
        {
            var start = new DateOnly(2020, 1, 1);
            for (var index = 0; index < 100_000; index++)
            {
                yield return [$"Artikel {index}", index, index * 1.25m, (index % 1000) / 10m, start.AddDays(index % 2000), new DateTime(2026, 12, 15, 8, 0, 0).AddMinutes(index), index % 2 == 0];
            }
        }

        Writer.Write([Sheet(Rows().Take(100))]);
        var watch = Stopwatch.StartNew();
        var content = Writer.Write([Sheet(Rows())]);
        watch.Stop();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        using var probe = new XlsxProbe(content);
        var sheet = probe.Text("xl/worksheets/sheet1.xml");
        sheet.Should().Contain("<row r=\"100005\"><c r=\"A100005\" t=\"inlineStr\"><is><t>Artikel 99999</t></is></c><c r=\"B100005\" s=\"4\"><v>99999</v></c>");
        sheet.Should().NotContain("<row r=\"100006\"");
    }
}
