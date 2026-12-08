#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Perioden der Mietpositionen im Befehl «invoices» (Bericht Mietperioden 08.12.2026): Perioden ohne
/// Datum (Fehler A), gerundete Periodenzahl (Fehler D, F-23) und Perioden übernommener Entwürfe
/// (Fehler C, mit Überschneidungen nach Nachprüfung RU offen 1). Jede ersetzte Angabe steht mit dem
/// Schlüssel der Periode im Bericht, auch nach einem Neuaufbau. Alle Schlüssel, Mengen und Daten sind
/// erfunden.
/// </summary>
public sealed partial class InvoiceImportFlowTests
{
    [Fact]
    public async Task FehlerA_Perioden_ohne_Datum_erhalten_ein_abgeleitetes_von_und_bis_und_stehen_im_Bericht()
    {
        var run = await RunAsync(DatelessInvoiceRows(), DatelessLineRows(), periodRows: DatelessPeriodRows());

        var periods = run.Invoices.Single(invoice => invoice.LegacyId == 21).Lines.SelectMany(line => line.Periods).ToDictionary(period => period.LegacyId!.Value);

        // «bis» aus dem Periodenende der Rechnung; «von» am Tag nach der früheren Periode derselben Mietkonto-Position.
        periods[2101].DateFrom.Should().Be(new DateOnly(2026, 1, 1));
        periods[2101].DateTo.Should().Be(new DateOnly(2026, 12, 31), "bisher Stichtag = von = bis; «fakturiert bis» bliebe am 31.12.2025");

        // Daten der Position, wie das Altsystem sie beim Speichern in die Periode schreibt.
        periods[2102].DateFrom.Should().Be(new DateOnly(2026, 2, 1));
        periods[2102].DateTo.Should().Be(new DateOnly(2026, 2, 28));

        // Ohne frühere Periode: drei Monate vor dem Tag nach «bis».
        periods[2103].DateFrom.Should().Be(new DateOnly(2026, 10, 1));
        periods[2103].DateTo.Should().Be(new DateOnly(2026, 12, 31));

        // Lücke vor der Periode: Die Periodenzahl begrenzt «von», die Lücke gilt nicht als verrechnet.
        periods[2104].DateFrom.Should().Be(new DateOnly(2026, 11, 1));
        periods[2104].DateTo.Should().Be(new DateOnly(2026, 12, 31));

        // Nur «von» fehlt: aus der Position. Nur «bis» fehlt: aus der Position.
        periods[2105].DateFrom.Should().Be(new DateOnly(2026, 5, 1));
        periods[2105].DateTo.Should().Be(new DateOnly(2026, 5, 31));
        periods[2106].DateFrom.Should().Be(new DateOnly(2026, 6, 16));
        periods[2106].DateTo.Should().Be(new DateOnly(2026, 6, 30));

        // Faktor 1.5 (gespeichert 2): anderthalb Monate in Halbmonaten zurück, nicht zwei ganze.
        periods[2107].Period.Should().Be(1.5m);
        periods[2107].DateFrom.Should().Be(new DateOnly(2026, 11, 16));
        periods[2107].DateTo.Should().Be(new DateOnly(2026, 12, 31));

        var report = run.Report;
        report.Issues.Should().Contain($"5 × {InvoiceImportFlow.PeriodWithoutDates} (intInvoiceItemPeriodID: 2101, 2102, 2103, 2104, 2107).");
        report.Issues.Should().Contain($"1 × {InvoiceImportFlow.PeriodWithoutFrom} (intInvoiceItemPeriodID: 2105).");
        report.Issues.Should().Contain($"1 × {InvoiceImportFlow.PeriodWithoutTo} (intInvoiceItemPeriodID: 2106).");
        report.Counts["Periode ohne Datum bis: «bis» aus dem Periodenende der Rechnung"].Should().Be(4);
        report.Counts["Periode ohne Datum bis: «bis» aus der Position"].Should().Be(2);
        report.Counts["Periode ohne Datum von: «von» aus der Position"].Should().Be(2);
        report.Counts["Periode ohne Datum von: «von» aus dem Tag nach dem spätesten «bis» der früheren Perioden der Mietkonto-Position"].Should().Be(1);
        report.Counts["Periode ohne Datum von: «von» aus der Periodenzahl (vom Tag nach «bis» zurückgerechnet)"].Should().Be(3);
        report.Counts[InvoiceImportFlow.PeriodCountFromFactor].Should().Be(2);
        report.Issues.Where(issue => issue.Contains("intInvoiceItemPeriodID", StringComparison.Ordinal)).Should().HaveCount(3, "datierte Perioden bleiben unverändert und ohne Befund");
        run.Invoices.Single(invoice => invoice.LegacyId == 20).Lines.SelectMany(line => line.Periods)
            .Select(period => (period.DateFrom, period.DateTo))
            .Should().BeEquivalentTo(new[] { (new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)), (new DateOnly(2025, 1, 1), new DateOnly(2025, 6, 30)) });
    }

    [Fact]
    public async Task FehlerD_Die_Periodenzahl_ist_der_Faktor_der_Position_wenn_seine_Rundung_den_gespeicherten_Wert_ergibt()
    {
        var invoices = new List<Dictionary<string, object?>> { With(InvoiceRow(30, 1_200_030, 45, "2026-04-02 00:00:00"), ("dtmPeriodEndDate", "2026-03-31 00:00:00")) };
        var lines = new List<Dictionary<string, object?>>
        {
            LineRow(301, 30, item: 52, factor: "0.50", isRent: true),
            LineRow(302, 30, item: 52, factor: "2.50", isRent: true),
            LineRow(303, 30, item: 52, factor: "0.25", isRent: true),
            LineRow(304, 30, item: 52, factor: "3.00", isRent: true),
            LineRow(305, 30, item: 52, factor: "1.00", isRent: true),
        };
        var periodRows = new List<Dictionary<string, object?>>
        {
            PeriodRow(3001, 301, period: "1"),
            PeriodRow(3002, 302, period: "3"),
            PeriodRow(3003, 303, period: "0"),
            PeriodRow(3004, 304, period: "2"),
            PeriodRow(3005, 305, period: "1"),
        };

        var run = await RunAsync(invoices, lines, periodRows: periodRows);

        var periods = run.Invoices.Single().Lines.SelectMany(line => line.Periods).ToDictionary(period => period.LegacyId!.Value, period => period.Period);
        periods.Should().BeEquivalentTo(new Dictionary<int, decimal> { [3001] = 0.5m, [3002] = 2.5m, [3003] = 0.25m, [3004] = 2m, [3005] = 1m });
        run.Report.Counts[InvoiceImportFlow.PeriodCountFromFactor].Should().Be(3);
        run.Report.Issues.Should().Contain($"1 × {InvoiceImportFlow.PeriodCountMismatch} (intInvoiceItemPeriodID: 3004).");
    }

    [Fact]
    public async Task FehlerC_Perioden_uebernommener_Entwuerfe_werden_gezaehlt_ein_bis_weit_nach_dem_Stichtag_steht_im_Bericht()
    {
        var invoices = new List<Dictionary<string, object?>>
        {
            With(InvoiceRow(40, 0, 35, "2026-03-10 00:00:00"), ("dtmPeriodEndDate", "2026-03-31 00:00:00")),
            With(InvoiceRow(41, 1_200_041, 45, "2026-03-10 00:00:00"), ("dtmPeriodEndDate", "2026-03-31 00:00:00")),
        };
        var lines = new List<Dictionary<string, object?>>
        {
            Dated(LineRow(401, 40, item: 52, factor: "160.00", isRent: true), "2026-03-01 00:00:00", "2039-06-30 00:00:00"),
            Dated(LineRow(402, 40, item: 52, factor: "1.00", isRent: true), "2026-03-01 00:00:00", "2026-03-31 00:00:00"),
            Dated(LineRow(411, 41, item: 52, factor: "66.00", isRent: true), "2026-04-01 00:00:00", "2031-09-30 00:00:00"),
        };
        var periodRows = new List<Dictionary<string, object?>>
        {
            Rent(PeriodRow(4001, 401, period: "160", from: "2026-03-01 00:00:00", to: "2039-06-30 00:00:00"), 885),
            Rent(PeriodRow(4002, 402, period: "1", from: "2026-03-01 00:00:00", to: "2026-03-31 00:00:00"), 886),
            Rent(PeriodRow(4101, 411, period: "66", from: "2026-04-01 00:00:00", to: "2031-09-30 00:00:00"), 887),
        };

        var run = await RunAsync(invoices, lines, periodRows: periodRows);

        run.Invoices.Single(invoice => invoice.LegacyId == 40).Status.Should().Be(InvoiceStatus.Draft);
        run.Report.Counts[InvoiceImportFlow.DraftPeriods].Should().Be(2, "nur die Perioden des Entwurfs zählen für die Sperre");
        run.Report.Issues.Should().Contain($"1 × {InvoiceImportFlow.DraftPeriodFarAhead} (intInvoiceItemPeriodID: 4001).");
        OverlapIssues(run.Report).Should().BeEmpty("jede Periode liegt auf einer eigenen Mietkonto-Position");
    }

    [Fact]
    public async Task FehlerC_Entwurfsperioden_ueber_einer_verbuchten_oder_einer_anderen_Entwurfsperiode_stehen_im_Bericht()
    {
        var run = await RunAsync(OverlapInvoiceRows(), OverlapLineRows(), periodRows: OverlapPeriodRows());

        // 5101 überdeckt die verbuchte 5001; 5102 und 5201 überdecken sich gegenseitig. Nicht genannt: 5103
        // (nur derselbe Entwurf), 5202 (der andere Entwurf liegt vor dem Stichjahr, bleibt im Altsystem) und
        // die Gutschrift 5401 (eine Gutschrift hält keine Perioden, wie in der Sperre).
        run.Report.Issues.Should().Contain($"1 × {InvoiceImportFlow.DraftPeriodOverlapsBooked} (intInvoiceItemPeriodID: 5101).");
        run.Report.Issues.Should().Contain($"2 × {InvoiceImportFlow.DraftPeriodOverlapsDraft} (intInvoiceItemPeriodID: 5102, 5201).");
        OverlapIssues(run.Report).Should().HaveCount(2);
        run.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Draft).Select(invoice => invoice.LegacyId).Should().BeEquivalentTo(new int?[] { 51, 52 });
    }

    [Fact]
    public async Task FehlerC_Ein_im_neuen_System_geaenderter_Entwurf_zaehlt_nicht_mehr_als_uebernommener_Entwurf()
    {
        var first = await RunAsync(OverlapInvoiceRows(), OverlapLineRows(), periodRows: OverlapPeriodRows());
        var changed = first.Invoices.Single(invoice => invoice.LegacyId == 52);
        ((IAuditStamp)changed).SetModified(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "pbeispiel");

        var second = await RunAsync(OverlapInvoiceRows(), OverlapLineRows(), existing: first.Invoices, dryRun: false, periodRows: OverlapPeriodRows());

        second.Report.NotUpdatedChanged.Should().Be(1);
        second.Report.Issues.Should().Contain($"1 × {InvoiceImportFlow.DraftPeriodOverlapsBooked} (intInvoiceItemPeriodID: 5101).");
        OverlapIssues(second.Report).Should().ContainSingle("den geänderten Entwurf prüft die Sperre beim Speichern im neuen System");
    }

    [Fact]
    public async Task Mit_rebuild_und_beim_zweiten_Lauf_bleiben_abgeleitete_Daten_und_Befunde_der_Perioden_gleich()
    {
        List<Dictionary<string, object?>> invoices = [.. DatelessInvoiceRows(), .. OverlapInvoiceRows()];
        List<Dictionary<string, object?>> lines = [.. DatelessLineRows(), .. OverlapLineRows()];
        List<Dictionary<string, object?>> periods = [.. DatelessPeriodRows(), .. OverlapPeriodRows()];

        var first = await RunAsync(invoices, lines, periodRows: periods);
        var rebuilt = await RunAsync(invoices, lines, existing: first.Invoices, dryRun: false, options: InvoiceImportOptions.Default with { Rebuild = true }, periodRows: periods);
        var again = await RunAsync(invoices, lines, existing: first.Invoices, dryRun: false, periodRows: periods);

        rebuilt.Report.Updated.Should().Be(first.Report.Imported);
        rebuilt.Report.Failed.Should().Be(0);
        PeriodValues(rebuilt).Should().Equal(PeriodValues(first));
        PeriodIssues(rebuilt.Report).Should().Equal(PeriodIssues(first.Report));
        PeriodIssues(first.Report).Should().HaveCount(5, "drei zu Fehler A, zwei zu Überschneidungen");
        PeriodCounts(rebuilt.Report).Should().BeEquivalentTo(PeriodCounts(first.Report));

        // Ohne --rebuild bleibt alles unverändert; die Prüfung auf Überschneidungen hängt nur am Export und am Bestand.
        again.Invoices.Should().BeEmpty();
        OverlapIssues(again.Report).Should().Equal(OverlapIssues(first.Report));
    }

    // ----- Exporte für die Perioden -----

    /// <summary>
    /// Rechnung 20 (Periodenende 31.12.2025) mit datierten Perioden der Mietkonto-Positionen 881 und 883;
    /// Rechnung 21 (Periodenende 31.12.2026) mit sieben Perioden ohne Datum oder mit nur einem Datum.
    /// </summary>
    private static List<Dictionary<string, object?>> DatelessInvoiceRows() =>
    [
        With(InvoiceRow(20, 1_200_020, 45, "2026-01-05 00:00:00"), ("dtmPeriodEndDate", "2025-12-31 00:00:00")),
        With(InvoiceRow(21, 1_200_021, 45, "2026-01-06 00:00:00"), ("dtmPeriodEndDate", "2026-12-31 00:00:00")),
    ];

    private static List<Dictionary<string, object?>> DatelessLineRows() =>
    [
        Dated(LineRow(201, 20, item: 52, factor: "12.00", isRent: true), "2025-01-01 00:00:00", "2025-12-31 00:00:00"),
        Dated(LineRow(202, 20, item: 52, factor: "6.00", isRent: true), "2025-01-01 00:00:00", "2025-06-30 00:00:00"),
        Dated(LineRow(211, 21, item: 52, factor: "12.00", isRent: true), null, null),
        Dated(LineRow(212, 21, item: 52, factor: "1.00", isRent: true), "2026-02-01 00:00:00", "2026-02-28 00:00:00"),
        Dated(LineRow(213, 21, item: 52, factor: "3.00", isRent: true), null, null),
        Dated(LineRow(214, 21, item: 52, factor: "2.00", isRent: true), "1900-01-01 00:00:00", "1900-01-01 00:00:00"),
        Dated(LineRow(215, 21, item: 52, factor: "1.00", isRent: true), "2026-05-01 00:00:00", "2026-05-31 00:00:00"),
        Dated(LineRow(216, 21, item: 52, factor: "0.50", isRent: true), "2026-06-16 00:00:00", "2026-06-30 00:00:00"),
        Dated(LineRow(217, 21, item: 52, factor: "1.50", isRent: true), null, null),
    ];

    private static List<Dictionary<string, object?>> DatelessPeriodRows() =>
    [
        Rent(PeriodRow(2001, 201, period: "12", from: "2025-01-01 00:00:00", to: "2025-12-31 00:00:00"), 881),
        Rent(PeriodRow(2002, 202, period: "6", from: "2025-01-01 00:00:00", to: "2025-06-30 00:00:00"), 883),
        Rent(Dated(PeriodRow(2101, 211, period: "12"), null, null), 881),
        Rent(Dated(PeriodRow(2102, 212, period: "1"), null, null), 882),
        Rent(Dated(PeriodRow(2103, 213, period: "3"), null, null), 884),
        Rent(Dated(PeriodRow(2104, 214, period: "2"), "1900-01-01 00:00:00", null), 883),
        Rent(Dated(PeriodRow(2105, 215, period: "1"), null, "2026-05-31 00:00:00"), 885),
        Rent(Dated(PeriodRow(2106, 216, period: "1"), "2026-06-16 00:00:00", null), 886),
        Rent(Dated(PeriodRow(2107, 217, period: "2"), null, null), 889),
    ];

    /// <summary>
    /// Verbuchte Rechnung 50, übernommene Entwürfe 51 und 52, Entwurf 53 vor dem Stichjahr (bleibt im
    /// Altsystem) und verbuchte Gutschrift 54; Mietkonto-Positionen 890 bis 892.
    /// </summary>
    private static List<Dictionary<string, object?>> OverlapInvoiceRows() =>
    [
        With(InvoiceRow(50, 1_200_050, 45, "2025-11-05 00:00:00"), ("dtmPeriodEndDate", "2025-10-31 00:00:00")),
        With(InvoiceRow(51, 0, 35, "2025-11-20 00:00:00"), ("dtmPeriodEndDate", "2025-11-30 00:00:00")),
        With(InvoiceRow(52, 0, 35, "2025-11-21 00:00:00"), ("dtmPeriodEndDate", "2025-11-30 00:00:00")),
        With(InvoiceRow(53, 0, 35, "2019-12-02 00:00:00"), ("dtmPeriodEndDate", "2019-12-31 00:00:00")),
        With(InvoiceRow(54, 1_200_054, 45, "2025-12-01 00:00:00", paymentType: 2), ("dtmPeriodEndDate", "2025-11-30 00:00:00")),
    ];

    private static List<Dictionary<string, object?>> OverlapLineRows() =>
    [
        Dated(LineRow(501, 50, item: 52, factor: "1.00", isRent: true), "2025-10-01 00:00:00", "2025-10-31 00:00:00"),
        Dated(LineRow(511, 51, item: 52, factor: "1.50", isRent: true), "2025-10-16 00:00:00", "2025-11-30 00:00:00"),
        Dated(LineRow(512, 51, item: 52, factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
        Dated(LineRow(513, 51, item: 52, factor: "0.50", isRent: true), "2025-11-01 00:00:00", "2025-11-15 00:00:00"),
        Dated(LineRow(521, 52, item: 52, factor: "0.50", isRent: true), "2025-11-16 00:00:00", "2025-11-30 00:00:00"),
        Dated(LineRow(522, 52, item: 52, factor: "1.00", isRent: true), "2025-12-01 00:00:00", "2025-12-31 00:00:00"),
        Dated(LineRow(531, 53, item: 52, factor: "1.00", isRent: true), "2025-12-01 00:00:00", "2025-12-31 00:00:00"),
        Dated(LineRow(541, 54, item: 52, factor: "0.50", isRent: true), "2025-11-16 00:00:00", "2025-11-30 00:00:00"),
    ];

    private static List<Dictionary<string, object?>> OverlapPeriodRows() =>
    [
        Rent(PeriodRow(5001, 501, period: "1", from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"), 890),
        Rent(PeriodRow(5101, 511, period: "2", from: "2025-10-16 00:00:00", to: "2025-11-30 00:00:00"), 890),
        Rent(PeriodRow(5102, 512, period: "1", from: "2025-11-01 00:00:00", to: "2025-11-30 00:00:00"), 891),
        Rent(PeriodRow(5103, 513, period: "1", from: "2025-11-01 00:00:00", to: "2025-11-15 00:00:00"), 891),
        Rent(PeriodRow(5201, 521, period: "1", from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00"), 891),
        Rent(PeriodRow(5202, 522, period: "1", from: "2025-12-01 00:00:00", to: "2025-12-31 00:00:00"), 892),
        Rent(PeriodRow(5301, 531, period: "1", from: "2025-12-01 00:00:00", to: "2025-12-31 00:00:00"), 892),
        Rent(PeriodRow(5401, 541, period: "1", from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00"), 891),
    ];

    private static Dictionary<string, object?> With(Dictionary<string, object?> row, params (string Key, object? Value)[] values)
    {
        foreach (var (key, value) in values)
        {
            row[key] = value;
        }

        return row;
    }

    /// <summary>Datum von und bis einer Position oder Periode; <c>null</c> = leer im Export.</summary>
    private static Dictionary<string, object?> Dated(Dictionary<string, object?> row, string? from, string? to) =>
        With(row, ("dtmDateFrom", from), ("dtmDateTo", to));

    private static Dictionary<string, object?> Rent(Dictionary<string, object?> row, int rentAccountLineId) =>
        With(row, ("intRentAccountDID", rentAccountLineId));

    private static List<(int? LegacyId, DateOnly DateFrom, DateOnly DateTo, decimal Period)> PeriodValues(FlowRun run) =>
    [
        .. run.Invoices
            .SelectMany(invoice => invoice.Lines)
            .SelectMany(line => line.Periods)
            .OrderBy(period => period.LegacyId)
            .Select(period => (period.LegacyId, period.DateFrom, period.DateTo, period.Period)),
    ];

    private static List<string> PeriodIssues(OrderImportReport report) =>
        [.. report.Issues.Where(issue => issue.Contains("intInvoiceItemPeriodID", StringComparison.Ordinal))];

    private static List<string> OverlapIssues(OrderImportReport report) =>
    [
        .. report.Issues.Where(issue =>
            issue.Contains(InvoiceImportFlow.DraftPeriodOverlapsBooked, StringComparison.Ordinal)
            || issue.Contains(InvoiceImportFlow.DraftPeriodOverlapsDraft, StringComparison.Ordinal)),
    ];

    private static Dictionary<string, int> PeriodCounts(OrderImportReport report) =>
        report.Counts
            .Where(entry => entry.Key.StartsWith("Periode ohne Datum", StringComparison.Ordinal)
                || entry.Key == InvoiceImportFlow.PeriodCountFromFactor
                || entry.Key == InvoiceImportFlow.DraftPeriods)
            .ToDictionary(entry => entry.Key, entry => entry.Value);
}
#endif
