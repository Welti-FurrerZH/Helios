#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Detailausgabe von «rent-period-check» (Option <c>--details</c>): Pfade, Prüfung von Lücken und
/// Überlappungen zwischen den alten Perioden einer Position, rückwärtsverträgliche Köpfe und die neuen Spalten
/// (Bericht Mietperioden, Abschnitt 8 Punkt 8). Alle Nummern sind frei erfunden.
/// </summary>
public sealed class RentPeriodCheckDetailsTests
{
    private const string OldPeriodHeader =
        "period_legacy_id;invoice_id;is_final_invoice;line_legacy_id;grid;entered_on;date_from;date_to;legacy_quantity;legacy_period;legacy_value;rebuilt_value;difference;rebuilt_segments";

    private const string OldLineHeader =
        "line_legacy_id;grid;entered_on;item_group_type;is_warehouse_rent;is_closed;legacy_billed_through;periods;first_from;last_to;overlaps;gaps;legacy_sum;rebuilt_window;difference;rebuilt_segments;movements";

    [Fact]
    public void Ohne_Option_gibt_es_keine_Detailausgabe()
    {
        RentPeriodCheck.DetailsPath(["rent-period-check", "--dir", "export", "--dry-run"]).Should().BeNull();
        RentPeriodCheck.DetailsPath(["rent-period-check", "--details"]).Should().BeNull();
    }

    [Fact]
    public void Die_Option_nennt_die_Datei_je_Periode_und_daneben_die_Dateien_je_Position_und_je_Rechnungszeile()
    {
        var path = RentPeriodCheck.DetailsPath(["rent-period-check", "--details", Path.Combine("pruefung", "perioden.csv"), "--dry-run"]);

        path.Should().Be(Path.GetFullPath(Path.Combine("pruefung", "perioden.csv")));
        RentPeriodCheckDetails.LinesPath(path!).Should().Be(Path.GetFullPath(Path.Combine("pruefung", "perioden-lines.csv")));
        RentPeriodCheckDetails.InvoiceLinesPath(path!).Should().Be(Path.GetFullPath(Path.Combine("pruefung", "perioden-invoice-lines.csv")));
    }

    [Fact]
    public void Lueckenlose_Perioden_zaehlen_weder_Luecke_noch_Ueberlappung()
    {
        RentPeriodCheckDetails.Coverage([Row(1, "2025-01-01", "2025-01-31"), Row(2, "2025-02-01", "2025-02-28")])
            .Should().Be((0, 0));
    }

    [Fact]
    public void Ueberlappung_und_Luecke_werden_je_Folgeperiode_gezaehlt()
    {
        var rows = new[]
        {
            Row(1, "2025-01-01", "2025-01-31"),
            Row(2, "2025-01-16", "2025-02-15"),
            Row(3, "2025-04-01", "2025-04-30"),
        };

        RentPeriodCheckDetails.Coverage(rows).Should().Be((1, 1));
    }

    [Fact]
    public void Eine_ganz_umfasste_Periode_ist_eine_Ueberlappung_und_verschiebt_das_erreichte_Ende_nicht()
    {
        var rows = new[]
        {
            Row(1, "2025-01-01", "2025-12-31"),
            Row(2, "2025-03-01", "2025-03-31"),
            Row(3, "2026-01-01", "2026-01-31"),
        };

        RentPeriodCheckDetails.Coverage(rows).Should().Be((1, 0));
    }

    [Fact]
    public void Die_bisherigen_Spalten_bleiben_vorne_und_die_neuen_stehen_hinten()
    {
        RentPeriodCheckDetails.PeriodHeader.Should().StartWith(OldPeriodHeader + ";");
        RentPeriodCheckDetails.LineHeader.Should().StartWith(OldLineHeader + ";");
        RentPeriodCheckDetails.PeriodHeader.Should().Contain(";invoice_line_legacy_id;").And.Contain(";invoice_status;");
        RentPeriodCheckDetails.LineHeader.Should().Contain(";gap_count;gap_rebuilt;movements_detail;").And.EndWith(";gap_credit_rebuilt");
        RentPeriodCheckDetails.InvoiceLineHeader.Should().Contain(";chf_raw_difference;").And.EndWith(";total_amount");
    }

    [Fact]
    public async Task Die_Detailausgabe_schreibt_drei_Dateien_mit_gleich_vielen_Feldern_wie_Koepfen()
    {
        var position = RentPeriodCheckFixtures.Position(9101, warehouseRent: true);
        RentPeriodCheckFixtures.Deliver(position, 1, 4m, new DateOnly(2025, 1, 1));
        RentPeriodCheckFixtures.Return(position, 2, 1m, new DateOnly(2025, 2, 10));
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var invoice = RentPeriodCheckFixtures.InvoiceLineOf(lineLegacyId: 5501, quantity: 4m, factor: 1m, unitPrice: 12.5m);
        RentPeriodCheckFixtures.Add(evaluation, position, RentPeriodCheckFixtures.Period(701, "2025-02-01", "2025-02-28", 4m, 1m), invoice, minQuantity: 2m);
        RentPeriodCheckFixtures.Add(evaluation, position, RentPeriodCheckFixtures.Period(702, "2025-04-01", "2025-04-30", 3m, 1m), invoice with { LineId = RentPeriodCheckFixtures.Id(2), LineLegacyId = 5502, LineQuantity = 3m });
        var result = evaluation.Evaluate();
        var directory = Path.Combine(Path.GetTempPath(), "helios-rpc-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "perioden.csv");
        try
        {
            await RentPeriodCheckDetails.WriteAsync(path, evaluation, result, CancellationToken.None);

            var periods = await File.ReadAllLinesAsync(path);
            var lines = await File.ReadAllLinesAsync(RentPeriodCheckDetails.LinesPath(path));
            var invoiceLines = await File.ReadAllLinesAsync(RentPeriodCheckDetails.InvoiceLinesPath(path));
            periods.Should().HaveCount(3);
            lines.Should().HaveCount(2);
            invoiceLines.Should().HaveCount(3);
            Fields(periods[1]).Should().HaveCount(Fields(RentPeriodCheckDetails.PeriodHeader).Length);
            Fields(lines[1]).Should().HaveCount(Fields(RentPeriodCheckDetails.LineHeader).Length);
            Fields(invoiceLines[1]).Should().HaveCount(Fields(RentPeriodCheckDetails.InvoiceLineHeader).Length);

            var first = Row(periods[0], periods[1]);
            first["period_legacy_id"].Should().Be("701");
            first["legacy_value"].Should().Be("4");
            first["invoice_line_legacy_id"].Should().Be("5501");
            first["invoice_status"].Should().Be("45");
            first["date_missing"].Should().Be("0");

            var position9101 = Row(lines[0], lines[1]);
            position9101["gap_count"].Should().Be("1", "März fehlt zwischen Februar und April");
            position9101["gap_rebuilt"].Should().Be("3");
            position9101["movements_detail"].Should().Be("2025-01-01:4:1:1:1|2025-02-10:-1:2:2:2");
            position9101["gap_next_to_undated"].Should().Be("0");
            position9101["gap_draft_count"].Should().Be("0");
            position9101["gap_credit_count"].Should().Be("0");

            var line5501 = Row(invoiceLines[0], invoiceLines[1]);
            line5501["total_amount"].Should().Be("50");
            line5501["chf_per_unit"].Should().Be("12.5");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(0, "=")]
    [InlineData(1, "R")]
    [InlineData(2, "N")]
    [InlineData(3, "MF")]
    [InlineData(4, "MP")]
    [InlineData(5, "S1")]
    [InlineData(6, "DD")]
    [InlineData(7, "GS")]
    public void Die_Einordnung_steht_mit_dem_Kurzzeichen_des_Berichts(int cause, string code) =>
        RentPeriodCheckDetails.CauseCode((RentLineCause)cause).Should().Be(code);

    private static string[] Fields(string line) => line.Split(';');

    private static Dictionary<string, string> Row(string header, string line) =>
        Fields(header).Zip(Fields(line)).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);

    private static RentCheckedPeriod Row(int id, string from, string to) =>
        new(id, DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture), 1m, 1m);
}
#endif
