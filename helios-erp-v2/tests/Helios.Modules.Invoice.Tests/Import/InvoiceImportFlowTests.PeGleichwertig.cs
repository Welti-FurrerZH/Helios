#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Paket PE, Entscheid C-096 (4) vom 15.12.2026: mehrdeutige verwaiste Mietperioden paaren, wo die Kandidaten gleichwertig
/// sind (<see cref="InvoiceLegacyOrphanPeriods"/>, Regeln 5 und 6). Gleiche verwaiste Perioden derselben Mietkonto-Position
/// an einer Zeile: die jüngste an die Zeile, die übrigen sind Doppel. Gleichwertige Zeilen ohne eigene Perioden: der Reihe
/// nach je Zeile eine Mietkonto-Position. Alles andere bleibt mehrdeutig. Alle Schlüssel, Mengen und Daten sind erfunden.
/// </summary>
public sealed partial class InvoiceImportFlowTests
{
    // ----- Regel 5: gleiche verwaiste Perioden an einer Zeile -----

    [Fact]
    public void PE_Gleichwertig_Regel_Von_gleichen_verwaisten_einer_Mietkonto_Position_kommt_die_juengste_an_die_Zeile_die_uebrigen_sind_Doppel()
    {
        Match(SameOrphanLines(), SameOrphans()).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Duplicate, 1),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.SupersededByOrphan, 1),
            new InvoiceLegacyOrphanMatch(12, InvoiceLegacyOrphanOutcome.Duplicate, 1),
            new InvoiceLegacyOrphanMatch(13, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(20, InvoiceLegacyOrphanOutcome.Duplicate, 2),
            new InvoiceLegacyOrphanMatch(21, InvoiceLegacyOrphanOutcome.Duplicate, 2),
            new InvoiceLegacyOrphanMatch(22, InvoiceLegacyOrphanOutcome.Assigned, 2),
            new InvoiceLegacyOrphanMatch(30, InvoiceLegacyOrphanOutcome.Duplicate, 3),
            new InvoiceLegacyOrphanMatch(31, InvoiceLegacyOrphanOutcome.Assigned, 3),
            new InvoiceLegacyOrphanMatch(40, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 3),
            new InvoiceLegacyOrphanMatch(41, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 3),
            new InvoiceLegacyOrphanMatch(50, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(51, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2));
    }

    // ----- Regel 6: gleichwertige Zeilen -----

    [Fact]
    public void PE_Gleichwertig_Regel_Gleichwertige_Zeilen_ohne_eigene_Perioden_bekommen_der_Reihe_nach_je_eine_Mietkonto_Position()
    {
        MatchWithOwn(SameLines(), SameLineOrphans()).Should().Equal(
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Duplicate, 2),
            new InvoiceLegacyOrphanMatch(12, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(13, InvoiceLegacyOrphanOutcome.Assigned, 2),
            new InvoiceLegacyOrphanMatch(14, InvoiceLegacyOrphanOutcome.Assigned, 11),
            new InvoiceLegacyOrphanMatch(15, InvoiceLegacyOrphanOutcome.Assigned, 12),
            new InvoiceLegacyOrphanMatch(21, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(31, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(41, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(42, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(43, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(51, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(52, InvoiceLegacyOrphanOutcome.Ambiguous, 0));
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Die_Paarung_haengt_nicht_an_der_Reihenfolge_der_Eingabe()
    {
        Match([.. Enumerable.Reverse(SameOrphanLines())], [.. Enumerable.Reverse(SameOrphans())])
            .Should().Equal(Match(SameOrphanLines(), SameOrphans()));
        MatchWithOwn([.. Enumerable.Reverse(SameLines())], [.. Enumerable.Reverse(SameLineOrphans())])
            .Should().Equal(MatchWithOwn(SameLines(), SameLineOrphans()));
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Gleich_heisst_Auftrag_Artikel_Position_Periodenzahl_Menge_und_Zeitraum_ein_Doppel_gilt_als_ueberholt()
    {
        var period = PeOrphan(10, item: 52);

        InvoiceLegacyOrphanPeriods.IsSame(period, PeOrphan(11, item: 52, isFinalInvoice: true)).Should().BeTrue("das Abschluss-Kennzeichen kommt von der jüngsten");
        InvoiceLegacyOrphanPeriods.IsSame(PeOrphan(12, item: 52, from: null, to: null), PeOrphan(13, item: 52, from: null, to: null)).Should().BeTrue();
        InvoiceLegacyOrphanPeriods.IsSame(period, PeOrphan(14, item: 52, period: 2m)).Should().BeFalse();
        InvoiceLegacyOrphanPeriods.IsSame(period, PeOrphan(15, item: 52, order: 700)).Should().BeFalse();
        InvoiceLegacyOrphanPeriods.IsSame(period, PeOrphan(16, item: 52, rentAccount: 881)).Should().BeFalse();
        InvoiceLegacyOrphanPeriods.IsSame(period, PeOrphan(17, item: 52, quantity: 2m)).Should().BeFalse();
        InvoiceLegacyOrphanPeriods.IsSame(period, PeOrphan(18, item: 52, to: "2025-01-30")).Should().BeFalse();

        var line = PeLine(1, item: 53, from: "2025-03-01", to: "2025-03-31", price: 10m);
        InvoiceLegacyOrphanPeriods.IsSameLine(line, PeLine(2, item: 53, from: "2025-03-01", to: "2025-03-31", price: 10m)).Should().BeTrue();
        InvoiceLegacyOrphanPeriods.IsSameLine(line, PeLine(3, item: 53, from: "2025-03-01", to: "2025-03-31", price: 12m)).Should().BeFalse();

        InvoiceLegacyOrphanPeriods.IsSuperseded(InvoiceLegacyOrphanOutcome.Duplicate).Should().BeTrue("seine Zeit trägt die gleiche an der Zeile");
        InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.Duplicate).Should().StartWith("Doppel")
            .And.NotBe(InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.SupersededByOrphan));
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Zeilen_verschiedener_Auftragspositionen_oder_Etappen_sind_nicht_gleichwertig()
    {
        var lines = new[]
        {
            // Auftrag 700, Positionen 7001 und 7002 mit gleichem Artikel, Zeitraum, Menge und Preis.
            PeLine(1, item: 53, order: 700, from: "2025-03-01", to: "2025-03-31", price: 10m, orderPosition: 7001),
            PeLine(2, item: 53, order: 700, from: "2025-03-01", to: "2025-03-31", price: 10m, orderPosition: 7002),
            PeLine(3, item: 54, order: 700, from: "2025-03-01", to: "2025-03-31", task: 801),
            PeLine(4, item: 54, order: 700, from: "2025-03-01", to: "2025-03-31", task: 802),
            PeLine(5, item: 55, order: 700, from: "2025-03-01", to: "2025-03-31", orderPosition: 7005),
            PeLine(6, item: 55, order: 700, from: "2025-03-01", to: "2025-03-31", orderPosition: 7005),
        };
        var orphans = new[]
        {
            // 100 gehört zu 7001, 99 zu 7002; der Export der Perioden sagt das nicht: der Reihe nach wäre über Kreuz.
            PeOrphan(100, item: 53, order: 700, from: "2025-03-01", to: "2025-03-31", rentAccount: 880),
            PeOrphan(99, item: 53, order: 700, from: "2025-03-01", to: "2025-03-31", rentAccount: 881),
            PeOrphan(110, item: 54, order: 700, from: "2025-03-01", to: "2025-03-31", rentAccount: 882),
            PeOrphan(120, item: 55, order: 700, from: "2025-03-01", to: "2025-03-31", rentAccount: 883),
        };

        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(99, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(100, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(110, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(120, InvoiceLegacyOrphanOutcome.Assigned, 5));
        InvoiceLegacyOrphanPeriods.IsSameLine(lines[0], lines[1]).Should().BeFalse();
        InvoiceLegacyOrphanPeriods.IsSameLine(lines[2], lines[3]).Should().BeFalse();
        InvoiceLegacyOrphanPeriods.IsSameLine(lines[4], lines[5]).Should().BeTrue();
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Eine_aeltere_Periode_einer_gepaarten_Mietkonto_Position_auf_die_keine_Zeile_passt_ist_ueberholt()
    {
        var lines = new[]
        {
            PeLine(1, item: 53, from: "2025-03-01", to: "2025-03-31"),
            PeLine(2, item: 53, from: "2025-03-01", to: "2025-03-31"),
            PeLine(3, item: 54, from: "2025-03-01", to: "2025-03-31"),
            PeLine(4, item: 54, from: "2025-03-01", to: "2025-03-31"),
            PeLine(5, item: 54, from: "2025-04-01", to: "2025-04-30"),
            PeLine(6, item: 54, from: "2025-04-01", to: "2025-04-30"),
        };
        var orphans = new[]
        {
            PeOrphan(50, item: 53, from: "2025-02-01", to: "2025-02-28", rentAccount: 880), // Vorgängerin von 51
            PeOrphan(51, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 880),
            PeOrphan(60, item: 53, from: "2025-02-01", to: "2025-02-28", rentAccount: 881), // Position nicht gepaart

            // Position 890 kam an zwei Zeilen (März und April): Wessen Vorgängerin 72 ist, bleibt offen.
            PeOrphan(70, item: 54, from: "2025-03-01", to: "2025-03-31", rentAccount: 890),
            PeOrphan(71, item: 54, from: "2025-04-01", to: "2025-04-30", rentAccount: 890),
            PeOrphan(72, item: 54, from: "2025-02-01", to: "2025-02-28", rentAccount: 890),
        };

        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(50, InvoiceLegacyOrphanOutcome.SupersededByOrphan, 1),
            new InvoiceLegacyOrphanMatch(51, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(60, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(70, InvoiceLegacyOrphanOutcome.Assigned, 3),
            new InvoiceLegacyOrphanMatch(71, InvoiceLegacyOrphanOutcome.Assigned, 5),
            new InvoiceLegacyOrphanMatch(72, InvoiceLegacyOrphanOutcome.Ambiguous, 0));
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Uhrzeiten_in_von_und_bis_zaehlen_nicht()
    {
        var lines = new[]
        {
            PeLine(1, item: 52, from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00", quantity: 2m),
            PeLine(2, item: 53, from: "2025-03-01 07:00:00", to: "2025-03-31 18:00:00"),
            PeLine(3, item: 53, from: "2025-03-01", to: "2025-03-31"),
        };
        var orphans = new[]
        {
            PeOrphan(10, item: 52, from: "2025-11-16 08:15:00", to: "2025-11-30 17:45:00", quantity: 2m, rentAccount: 880),
            PeOrphan(11, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m, rentAccount: 880),
            PeOrphan(20, item: 53, from: "2025-03-01 12:00:00", to: "2025-03-31 12:00:00", rentAccount: 881),
        };

        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Duplicate, 1),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(20, InvoiceLegacyOrphanOutcome.Assigned, 2));
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Traegt_eine_Zeile_der_Gruppe_eine_eigene_Periode_derselben_Mietkonto_Position_bleibt_es_mehrdeutig()
    {
        var lines = new[] { PeLine(1, item: 53, from: "2025-03-01", to: "2025-03-31"), PeLine(2, item: 53, from: "2025-03-01", to: "2025-03-31") };
        var orphans = new[] { PeOrphan(10, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 880) };

        // Die Zeilen sind nicht gleichwertig (Zeile 1 trägt die Position schon); ob 10 die Vorgängerin dieser Periode ist
        // oder zu Zeile 2 gehört, sagt der Export nicht.
        var own = new[] { PeOrphan(90, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 880) };
        InvoiceLegacyOrphanPeriods.Match(lines, orphans, lineId => lineId == 1 ? own : [])
            .Should().Equal(new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Ambiguous, 0));
    }

    [Fact]
    public void PE_Gleichwertig_Regel_Perioden_ohne_Mietkonto_Position_zaehlen_als_eigene_Einheiten()
    {
        var lines = new[] { PeLine(1, item: 53, from: "2025-03-01", to: "2025-03-31"), PeLine(2, item: 53, from: "2025-03-01", to: "2025-03-31") };
        var orphans = new[]
        {
            PeOrphan(10, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 880),
            PeOrphan(11, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 0),
            PeOrphan(12, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 0),
        };

        // Drei Einheiten auf zwei Zeilen, nur wegen der beiden ohne Mietkonto-Position: mehrdeutig.
        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(12, InvoiceLegacyOrphanOutcome.Ambiguous, 0));
    }

    // ----- Ablauf -----

    [Fact]
    public async Task PE_Gleichwertig_Regel_6_im_Ablauf_Doppel_und_Vorgaengerinnen_sperren_nicht_und_eine_alte_Rechnung_wird_einmal_neu_aufgebaut()
    {
        IReadOnlyList<InvoiceLegacyOrphanDetail> details = [];
        var first = await RunPeAsync(periodRows: PeriodRowsWithSameLines(), lineRows: LineRowsWithSameLines(), inspect: flow => details = [.. flow.OrphanDetails]);

        var draft = PeriodKeys(first.Invoices.Single(invoice => invoice.LegacyId == 60));
        draft[605].Should().Equal(6021);
        draft[606].Should().BeEmpty();
        PeriodKeys(first.Invoices.Single(invoice => invoice.LegacyId == 61)).Should().BeEquivalentTo(new Dictionary<int, int[]>
        {
            [611] = [6103, 6104],
            [612] = [6110],
            [613] = [6112],
        });

        var report = first.Report;
        report.Issues.Should().Contain(
            $"8 × {InvoiceImportFlow.OrphanReassigned} (intInvoiceItemPeriodID → intInvoiceDID: 6001 → 602, 6003 → 603, 6007 → 603, 6021 → 605, 6103 → 611, 6104 → 611, 6110 → 612, 6112 → 613).");
        report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.Duplicate, "6020, 6111"));
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.SupersededByOrphan)].Should().Be(4);
        var rows = InvoiceLegacyOrphanPeriods.DetailsText(details).Split('\n');
        rows.Should().Contain("6022;60;920;52;Entwurf;nicht übernommen;605;" + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.SupersededByOrphan));
        rows.Should().Contain("6113;61;910;51;verbucht;nicht übernommen;612;" + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.SupersededByOrphan));

        // Weder das Doppel 6020 noch die Vorgängerin 6022 des Entwurfs gelten als nicht gesperrt; 6111 und 6113 der
        // verbuchten Rechnung zählen nicht als verbucht ohne Zeile.
        report.Issues.Should().Contain($"2 × {InvoiceImportFlow.DraftOrphanNotLocked} (intInvoiceItemPeriodID: 6002, 6006).");
        report.Counts[InvoiceImportFlow.BookedOrphanSpans].Should().Be(1);
        report.Counts[InvoiceImportFlow.DraftPeriods].Should().Be(5);

        // Eine Rechnung aus einem Lauf nach alter Regel (6110 und 6112 waren mehrdeutig) wird einmal neu aufgebaut ...
        var second = await RunPeAsync(
            existing: first.Invoices,
            dryRun: false,
            periodRows: PeriodRowsWithSameLines(),
            lineRows: LineRowsWithSameLines(),
            adjustPeriods: (invoice, ids) => Change(invoice, 61, () => ids.ExceptWith([6110, 6112])));

        second.Report.Updated.Should().Be(1);
        second.Report.Counts[InvoiceImportFlow.PeriodsRebuild].Should().Be(1);
        var rebuilt = second.Invoices.Should().ContainSingle().Subject;
        rebuilt.LegacyId.Should().Be(61);
        PeriodKeys(rebuilt).Should().BeEquivalentTo(PeriodKeys(first.Invoices.Single(invoice => invoice.LegacyId == 61)));

        // ... und bleibt danach unverändert.
        var current = first.Invoices.Where(invoice => invoice.LegacyId != 61).Append(rebuilt).ToList();
        var third = await RunPeAsync(existing: current, dryRun: false, periodRows: PeriodRowsWithSameLines(), lineRows: LineRowsWithSameLines());

        third.Invoices.Should().BeEmpty();
        third.Report.Unchanged.Should().Be(3);
        third.Report.Counts.Should().NotContainKey(InvoiceImportFlow.PeriodsRebuild);
        third.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(8);
        OrphanIssues(third.Report).Should().Equal(OrphanIssues(report));
    }

    [Fact]
    public async Task PE_Gleichwertig_Doppel_kommen_nicht_an_die_Zeile_zaehlen_weder_als_nicht_gesperrt_noch_als_verbucht_und_bleiben_im_zweiten_Lauf_gleich()
    {
        IReadOnlyList<InvoiceLegacyOrphanDetail> details = [];
        var first = await RunPeAsync(periodRows: PeriodRowsWithCopies(), inspect: flow => details = [.. flow.OrphanDetails]);

        PeriodKeys(first.Invoices.Single(invoice => invoice.LegacyId == 60))[604].Should().Equal(6009, 6040);
        var booked = first.Invoices.Single(invoice => invoice.LegacyId == 61);
        PeriodKeys(booked)[611].Should().Equal(6103, 6104, 6106, 6108);
        booked.Lines.Single().Periods.Single(period => period.LegacyId == 6106).IsFinalInvoice.Should().BeTrue("die jüngste trägt den letzten Stand");

        var report = first.Report;
        report.Issues.Should().Contain(
            $"8 × {InvoiceImportFlow.OrphanReassigned} (intInvoiceItemPeriodID → intInvoiceDID: 6001 → 602, 6003 → 603, 6007 → 603, 6009 → 604, 6103 → 611, 6104 → 611, 6106 → 611, 6108 → 611).");
        report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.Duplicate, "6008, 6105, 6107"));
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.Duplicate)].Should().Be(3);
        report.Counts[NotTakenWithoutOrphan].Should().Be(13);

        // Das Doppel 6008 des Entwurfs ist nicht «nicht gesperrt» (6009 hält die Zeit), 6105 und 6107 der verbuchten
        // Rechnung zählen nicht als verbucht ohne Zeile (6106 und 6108 stehen an der Zeile).
        report.Issues.Should().Contain($"2 × {InvoiceImportFlow.DraftOrphanNotLocked} (intInvoiceItemPeriodID: 6002, 6006).");
        report.Counts[InvoiceImportFlow.BookedOrphanSpans].Should().Be(1);
        report.Counts[InvoiceImportFlow.DraftPeriods].Should().Be(5);
        report.Issues.Should().Contain($"2 × {InvoiceImportFlow.DraftPeriodOverlapsBooked} (intInvoiceItemPeriodID: 6001, 6003).");

        var rows = InvoiceLegacyOrphanPeriods.DetailsText(details).Split('\n');
        rows.Should().Contain("6105;61;901;52;verbucht;nicht übernommen;611;" + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.Duplicate));
        rows.Should().Contain("6106;61;901;52;verbucht;zugeordnet;611;zugeordnet");

        var second = await RunPeAsync(existing: first.Invoices, dryRun: false, periodRows: PeriodRowsWithCopies());

        second.Invoices.Should().BeEmpty();
        second.Report.Unchanged.Should().Be(3);
        second.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(8);
        second.Report.Counts.Should().NotContainKey(InvoiceImportFlow.PeriodsRebuild);
        OrphanIssues(second.Report).Should().Equal(OrphanIssues(report));
    }

    // ----- Aufbau -----

    /// <summary>
    /// <see cref="PePeriodRows"/> mit Abschriften: 6008 und 6009 gleich an Zeile 604 des Entwurfs 60 (Zeitraum und Menge der
    /// Zeile); 6105 und 6106 gleich an Zeile 611 der verbuchten Rechnung 61, nur 6106 mit Abschluss-Kennzeichen; 6107 und
    /// 6108 gleich an Zeile 611, ohne deren Zeitraum (die Zeile wurde danach von Hand geändert).
    /// </summary>
    private static List<Dictionary<string, object?>> PeriodRowsWithCopies() =>
    [
        .. PePeriodRows(),
        PeOrphanRow(6008, 60, item: 51, order: 0, quantity: "1.00", rentAccount: 903),
        PeOrphanRow(6009, 60, item: 51, order: 0, quantity: "1.00", rentAccount: 903),
        PeOrphanRow(6105, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 901, from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00"),
        With(
            PeOrphanRow(6106, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 901, from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00"),
            ("IsLastInvoice", 1)),
        PeOrphanRow(6107, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 902, from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"),
        PeOrphanRow(6108, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 902, from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"),
    ];

    /// <summary>
    /// <see cref="PeLineRows"/> mit zwei gleichwertigen Zeilen je Rechnung: 605 und 606 am Entwurf 60 (Artikel 52, Auftrag
    /// 700, November, Menge 1), 612 und 613 an der verbuchten Rechnung 61 (Artikel 51, November, Menge 1).
    /// </summary>
    private static List<Dictionary<string, object?>> LineRowsWithSameLines()
    {
        var rows = PeLineRows();
        rows.InsertRange(
            rows.FindIndex(row => (int)row["intInvoiceDID"]! == 611),
            [
                Dated(LineRow(605, 60, item: 52, order: 700, factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
                Dated(LineRow(606, 60, item: 52, order: 700, factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
            ]);
        rows.InsertRange(
            rows.FindIndex(row => (int)row["intInvoiceDID"]! == 621),
            [
                Dated(LineRow(612, 61, item: 51, factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
                Dated(LineRow(613, 61, item: 51, factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
            ]);
        return rows;
    }

    /// <summary>
    /// <see cref="PePeriodRows"/> mit verwaisten Perioden für die gleichwertigen Zeilen (<see cref="LineRowsWithSameLines"/>):
    /// am Entwurf 6020 und 6021 gleich (Position 920), 6022 deren Vorgängerin im Oktober; an der verbuchten Rechnung 6110
    /// (Position 910) und 6111 und 6112 gleich (Position 911), 6113 die Vorgängerin von 6110 im Oktober.
    /// </summary>
    private static List<Dictionary<string, object?>> PeriodRowsWithSameLines() =>
    [
        .. PePeriodRows(),
        PeOrphanRow(6020, 60, item: 52, order: 700, quantity: "1.00", rentAccount: 920),
        PeOrphanRow(6021, 60, item: 52, order: 700, quantity: "1.00", rentAccount: 920),
        PeOrphanRow(6022, 60, item: 52, order: 700, quantity: "1.00", rentAccount: 920, from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"),
        PeOrphanRow(6110, 61, item: 51, order: 0, quantity: "1.00", rentAccount: 910),
        PeOrphanRow(6111, 61, item: 51, order: 0, quantity: "1.00", rentAccount: 911),
        PeOrphanRow(6112, 61, item: 51, order: 0, quantity: "1.00", rentAccount: 911),
        PeOrphanRow(6113, 61, item: 51, order: 0, quantity: "1.00", rentAccount: 910, from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"),
    ];

    private static LegacyInvoiceLineRow[] SameOrphanLines() =>
    [
        PeLine(1, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m),
        PeLine(2, item: 53), // ohne Zeitraum: keine passt
        PeLine(3, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m),
    ];

    private static LegacyInvoiceLinePeriodRow[] SameOrphans() =>
    [
        // 10, 12 und 13 gleich mit Zeitraum und Menge der Zeile; 11 ist ihre Vorgängerin.
        PeOrphan(10, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m, rentAccount: 880),
        PeOrphan(11, item: 52, from: "2025-11-01", to: "2025-11-15", quantity: 2m, rentAccount: 880),
        PeOrphan(12, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m, rentAccount: 880),
        PeOrphan(13, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m, rentAccount: 880, isFinalInvoice: true),

        // Alle gleich, keine trägt den Zeitraum der Zeile: wie eine einzelne (Regel 2).
        PeOrphan(20, item: 53, rentAccount: 881),
        PeOrphan(21, item: 53, rentAccount: 881),
        PeOrphan(22, item: 53, rentAccount: 881),

        // Gleich bis auf das Abschluss-Kennzeichen: die jüngste, auch wenn die ältere es trägt.
        PeOrphan(30, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m, rentAccount: 882, isFinalInvoice: true),
        PeOrphan(31, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m, rentAccount: 882),

        // Beide tragen Zeitraum und Menge der Zeile, aber eine andere Periodenzahl: nicht gleich, mehrdeutig.
        PeOrphan(40, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m, rentAccount: 883),
        PeOrphan(41, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m, rentAccount: 883, period: 2m),

        // Keine passt, und sie sind nicht gleich: mehrdeutig wie bisher.
        PeOrphan(50, item: 53, rentAccount: 884),
        PeOrphan(51, item: 53, rentAccount: 884, period: 2m),
    ];

    private static LegacyInvoiceLineRow[] SameLines() =>
    [
        PeLine(1, item: 53, from: "2025-03-01", to: "2025-03-31", price: 10m),
        PeLine(2, item: 53, from: "2025-03-01", to: "2025-03-31", price: 10m),
        PeLine(3, item: 54, from: "2025-03-01", to: "2025-03-31", price: 10m),
        PeLine(4, item: 54, from: "2025-03-01", to: "2025-03-31", price: 12m), // anderer Preis
        PeLine(5, item: 55, from: "2025-03-01", to: "2025-03-31"), // trägt eine eigene Periode
        PeLine(6, item: 55, from: "2025-03-01", to: "2025-03-31"),
        PeLine(7, item: 56, from: "2025-03-01", to: "2025-03-31"),
        PeLine(8, item: 56, from: "2025-03-01", to: "2025-03-31"),
        PeLine(9, item: 57, from: "2025-03-01", to: "2025-03-31"),
        PeLine(10, item: 57, from: "2025-03-01", to: "2025-03-31"),
        PeLine(11, item: 58, from: "2025-03-01", to: "2025-03-31"),
        PeLine(12, item: 58, from: "2025-03-01", to: "2025-03-31"),
    ];

    private static LegacyInvoiceLinePeriodRow[] SameLineOrphans() =>
    [
        // Zwei Mietkonto-Positionen auf zwei gleichwertigen Zeilen: 880 (11 und 13 gleich) und 881 (12); nach der jüngsten
        // geordnet 12, 13, also 12 an Zeile 1, 13 an Zeile 2, 11 ist das Doppel von 13.
        PeOrphan(11, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 880),
        PeOrphan(12, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 881),
        PeOrphan(13, item: 53, from: "2025-03-01", to: "2025-03-31", rentAccount: 880),

        // Ohne Mietkonto-Position zählt jede für sich: 14 an Zeile 11, 15 an Zeile 12.
        PeOrphan(14, item: 58, from: "2025-03-01", to: "2025-03-31", rentAccount: 0),
        PeOrphan(15, item: 58, from: "2025-03-01", to: "2025-03-31", rentAccount: 896),

        // Andere Preise, eine eigene Periode, mehr Positionen als Zeilen, ungleiche derselben Position: mehrdeutig.
        PeOrphan(21, item: 54, from: "2025-03-01", to: "2025-03-31", rentAccount: 890),
        PeOrphan(31, item: 55, from: "2025-03-01", to: "2025-03-31", rentAccount: 891),
        PeOrphan(41, item: 56, from: "2025-03-01", to: "2025-03-31", rentAccount: 892),
        PeOrphan(42, item: 56, from: "2025-03-01", to: "2025-03-31", rentAccount: 893),
        PeOrphan(43, item: 56, from: "2025-03-01", to: "2025-03-31", rentAccount: 894),
        PeOrphan(51, item: 57, from: "2025-03-01", to: "2025-03-31", rentAccount: 895),
        PeOrphan(52, item: 57, from: "2025-03-01", to: "2025-03-31", rentAccount: 895, period: 2m),
    ];

    /// <summary>Wie <see cref="Match"/>; Zeile 5 trägt eine eigene Periode (einer anderen Mietkonto-Position).</summary>
    private static IReadOnlyList<InvoiceLegacyOrphanMatch> MatchWithOwn(IReadOnlyList<LegacyInvoiceLineRow> lines, IReadOnlyList<LegacyInvoiceLinePeriodRow> orphans) =>
        InvoiceLegacyOrphanPeriods.Match(lines, orphans, lineId => lineId == 5 ? [PeOrphan(90, item: 55, rentAccount: 899)] : []);
}
#endif
