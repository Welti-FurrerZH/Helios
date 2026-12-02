#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Abläufe von «rent-period-check» (Zählung, Bewegungen wie die Periodenquelle), «rent-history-counter»
/// (Probelauf, Zählung, Reihenfolge R-54) und «rent-links» (Blockschleife) ohne Datenbank (Paket MU; Entwurf
/// Mietkonto 7.2, 7.4, 7.6). Alle Nummern sind frei erfunden.
/// </summary>
public sealed class RentCheckCounterLinkFlowTests
{
    private static readonly Guid _tenant = Id(1);
    private static readonly DateOnly _from = new(2025, 2, 1);
    private static readonly DateOnly _to = new(2025, 2, 15);

    // ----- rent-period-check -----

    [Fact]
    public void Eine_uebernommene_Buchung_mit_negativer_Menge_gilt_wie_in_der_Periodenquelle_nach_dem_Vorzeichen()
    {
        // Vorher entschied die Bewegungsart: eine Lieferung mit negativer Menge war keine Rückgabe, eine Rücknahme
        // mit negativer Menge blieb eine. Die Rechnung (RentPeriodSources.ToInput) entscheidet nach dem Vorzeichen.
        var line = Line(9001);
        line.ImportLegacyEntry(Entry(1, RentMoveType.Delivery, RentEntryKind.Delivery, 10m, new DateOnly(2025, 1, 10)));
        line.ImportLegacyEntry(Entry(2, RentMoveType.Delivery, RentEntryKind.Correction, -3m, new DateOnly(2025, 1, 20)));
        line.ImportLegacyEntry(Entry(3, RentMoveType.Return, RentEntryKind.Correction, -2m, new DateOnly(2025, 1, 25)));

        var movements = RentPeriodComparer.Movements(line);

        movements.Should().HaveCount(3);
        movements[0].Should().Be(new RentMovement(new DateOnly(2025, 1, 10), 10m, false));
        movements[1].Should().Be(new RentMovement(new DateOnly(2025, 1, 20), -3m, true), "negative Menge einer Lieferung: Rückgabe");
        movements[2].Should().Be(new RentMovement(new DateOnly(2025, 1, 25), 2m, false), "negative Menge einer Rücknahme: Zugang");
        movements.Should().Equal(RentBalance.MovementsOf(line.Entries));
    }

    [Fact]
    public void Der_Prueflauf_zaehlt_Perioden_ohne_Position_gleiche_und_abweichende_mit_Summen()
    {
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(_tenant, dryRun: true, legacyCompanyId: 1, report);
        var line = Line(9001);
        line.ImportLegacyEntry(Entry(1, RentMoveType.Delivery, RentEntryKind.Delivery, 10m, new DateOnly(2025, 1, 10)));
        var rebuilt = RentPeriodComparer.Compare(
            new RentCheckedPeriod(0, _from, _to, 0m, 0m),
            line.Item.Grid,
            RentalValues.SwissDate(line.EnteredAt),
            RentPeriodComparer.Movements(line)).Rebuilt;
        rebuilt.Should().BeGreaterThan(0m, "zehn Stück stehen den ganzen Zeitraum beim Kunden");
        var totals = new RentPeriodCheckTotals();

        totals.Add(run, new RentCheckedPeriod(501, _from, _to, 1m, 1m), line: null);
        totals.Add(run, new RentCheckedPeriod(502, _from, _to, rebuilt, 1m), line);
        totals.Add(run, new RentCheckedPeriod(503, _from, _to, rebuilt + 2m, 1m), line);
        totals.Finish(run);

        report.NotImported.Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckTotals.WithoutLine).Should().Be(1);
        totals.Checked.Should().Be(2);
        totals.Deviations.Should().Be(1);
        report.Unchanged.Should().Be(1);
        report.Updated.Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckTotals.Deviation).Should().Be(1);
        totals.LegacySum.Should().Be(rebuilt + rebuilt + 2m);
        totals.RebuiltSum.Should().Be(2 * rebuilt);
        totals.DifferenceSum.Should().Be(-2m);
        totals.AbsoluteDifferenceSum.Should().Be(2m);
        report.Counts["Perioden verglichen"].Should().Be(2);
        report.Counts["Perioden mit Abweichung"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("1 von 2 Perioden weichen ab, Summe der Abweichungen -2.00 (im Betrag 2.00)", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("intInvoiceItemPeriodID", StringComparison.Ordinal));
    }

    // ----- rent-history-counter -----

    [Fact]
    public async Task Ohne_Zaehler_legt_der_Befehl_ihn_auf_den_alten_Stand_an()
    {
        var counter = new CounterFake(highest: 0, current: null);

        var report = await counter.RunAsync(legacy: 1000, dryRun: false);

        report.Imported.Should().Be(1);
        report.Batches.Should().Be(1);
        counter.Raised.Should().Equal(1000);
        report.Failed.Should().Be(0);
        report.Issues.Should().Contain(issue => issue.Contains("neuer Stand 1000 (nächste Projektbuchung 1001)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Im_Probelauf_schreibt_der_Befehl_nichts()
    {
        var counter = new CounterFake(highest: 0, current: null);

        var report = await counter.RunAsync(legacy: 1000, dryRun: true);

        report.Imported.Should().Be(1, "der Probelauf zählt wie der echte Lauf");
        report.Batches.Should().Be(0);
        counter.Raised.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_tieferer_Zaehler_wird_gehoben_ein_hoeherer_bleibt()
    {
        var lower = new CounterFake(highest: 0, current: 900);
        var higher = new CounterFake(highest: 1150, current: 1200);

        var updated = await lower.RunAsync(legacy: 1000, dryRun: false);
        var unchanged = await higher.RunAsync(legacy: 1000, dryRun: false);

        updated.Updated.Should().Be(1);
        lower.Raised.Should().Equal(1000);
        unchanged.Unchanged.Should().Be(1);
        unchanged.Batches.Should().Be(0);
        higher.Raised.Should().BeEmpty("der Zähler wird nie gesenkt");
    }

    [Fact]
    public async Task Lief_der_Nachtlauf_vor_dem_Befehl_meldet_der_Bericht_die_Schluessel_als_Fehler()
    {
        // R-54: Die Schlüssel 1 bis 5 stehen im Altsystem schon als xsdId in trtProjektBuchung.
        var counter = new CounterFake(highest: 5, current: 5, keysUpToLegacy: 5);

        var report = await counter.RunAsync(legacy: 1000, dryRun: false);

        counter.CountedUpTo.Should().Equal(1000);
        report.Failed.Should().Be(5, "Rückgabewert 2");
        report.Issues.Should().Contain(issue => issue.StartsWith("R-54: 5 Einträge", StringComparison.Ordinal));
        counter.Raised.Should().Equal([1000L], "der Zähler wird trotzdem gehoben: alle späteren Schlüssel sind sicher");
    }

    [Fact]
    public async Task Ohne_alten_Stand_entfaellt_die_Pruefung_der_Reihenfolge()
    {
        var counter = new CounterFake(highest: 5, current: 5, keysUpToLegacy: 5);

        var report = await counter.RunAsync(legacy: null, dryRun: false);

        counter.CountedUpTo.Should().BeEmpty();
        report.Failed.Should().Be(0);
        report.Unchanged.Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("nennt keinen Zähler", StringComparison.Ordinal));
    }

    // ----- rent-links -----

    [Fact]
    public async Task Die_Blockschleife_blaettert_nach_altem_Schluessel_und_schreibt_je_Block()
    {
        var links = new LinkFake();

        var (report, run) = await links.RunAsync(dryRun: false);

        links.Loads.Should().Equal((0, 2), (2, 2), (3, 2));
        run.DryRun.Should().BeFalse();
        links.Updates.Should().HaveCount(2);
        links.Updates[0].Should().Equal((Id(601), Id(9001)));
        links.Updates[1].Should().Equal((Id(603), Id(9002)));
        report.SourceRows.Should().Be(3);
        report.Updated.Should().Be(2);
        report.NotImported.Should().Be(1, "die Position 9003 ist nicht übernommen");
        report.Batches.Should().Be(2);
        report.Counts["Perioden ohne Verweis mit altem Positionsschlüssel (gelesen)"].Should().Be(3);
        report.Issues.Should().Contain(issue => issue.Contains("intRentAccountDID", StringComparison.Ordinal) && issue.Contains("9003", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Im_Probelauf_schreibt_rent_links_nichts_und_zaehlt_trotzdem()
    {
        var links = new LinkFake();

        var (report, _) = await links.RunAsync(dryRun: true);

        links.Updates.Should().BeEmpty();
        report.Updated.Should().Be(2);
        report.Batches.Should().Be(0);
    }

    [Fact]
    public async Task Schon_gesetzte_Verweise_zaehlen_als_unveraendert()
    {
        var links = new LinkFake { Changed = 0 };

        var (report, _) = await links.RunAsync(dryRun: false);

        report.Updated.Should().Be(0);
        report.Unchanged.Should().Be(2);
    }

    [Fact]
    public async Task Ein_nicht_aufsteigender_Block_bricht_die_Schleife_ab()
    {
        var links = new LinkFake { Stuck = true };

        var act = () => links.RunAsync(dryRun: false);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*nicht aufsteigend*");
    }

    // ----- Hilfen -----

    private static RentAccountLine Line(int legacyId) => RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
    {
        LegacyId = legacyId,
        AccountId = RentAccountId.New(),
        Reference = new RentLineReference(
            Id(700), Id(800), null, 1_000_700, new DateOnly(2025, 1, 5), 1, null, null, Id(15), null, null, IsOrderDeleted: false),
        Item = new RentItemSnapshot(Id(50), 1, false, false),
        Quantity = 10m,
        ReturnedQuantity = 0m,
        EnteredAt = new DateTimeOffset(2025, 1, 10, 8, 0, 0, TimeSpan.Zero),
        IsClosed = false,
    });

    private static RentJournalEntryLegacyData Entry(int legacyId, RentMoveType moveType, RentEntryKind kind, decimal quantity, DateOnly valueDate) => new()
    {
        LegacyId = legacyId,
        MoveType = moveType,
        Kind = kind,
        Quantity = quantity,
        ValueDate = valueDate,
        MovedAt = new DateTimeOffset(valueDate.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero),
        IsRecordedInHistory = false,
    };

    private static Guid Id(int value) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{value:D12}"));

    /// <summary>Zähler und Mietverlauf ohne Datenbank.</summary>
    private sealed class CounterFake(long highest, long? current, int keysUpToLegacy = 0)
    {
        public List<long> Raised { get; } = [];

        public List<long> CountedUpTo { get; } = [];

        public async Task<OrderImportReport> RunAsync(long? legacy, bool dryRun)
        {
            var report = new OrderImportReport { Command = RentHistoryCounterImport.Command, DryRun = dryRun, LegacyCompanyId = 1, SourceRows = 1 };
            var flow = new RentHistoryCounterFlow
            {
                Report = report,
                DryRun = dryRun,
                LegacyCounter = legacy,
                LoadHighest = _ => Task.FromResult(highest),
                CountKeysUpTo = (last, _) =>
                {
                    CountedUpTo.Add(last);
                    return Task.FromResult(keysUpToLegacy);
                },
                LoadCurrent = _ => Task.FromResult(current),
                Raise = (target, _) =>
                {
                    Raised.Add(target);
                    return Task.FromResult(1);
                },
            };

            await flow.RunAsync(CancellationToken.None);
            return report;
        }
    }

    /// <summary>Rechnungsperioden ohne Verweis und die Positionen des Mietkontos ohne Datenbank.</summary>
    private sealed class LinkFake
    {
        private readonly List<RentUnlinkedPeriod> _periods =
        [
            new RentUnlinkedPeriod(1, Id(601), 9001),
            new RentUnlinkedPeriod(2, Id(602), 9003),
            new RentUnlinkedPeriod(3, Id(603), 9002),
        ];

        public List<(int After, int Take)> Loads { get; } = [];

        public List<List<(Guid Period, Guid Line)>> Updates { get; } = [];

        public int? Changed { get; init; }

        public bool Stuck { get; init; }

        public async Task<(OrderImportReport Report, OrderImportRun Run)> RunAsync(bool dryRun)
        {
            var report = new OrderImportReport { Command = RentLinkImport.Command, DryRun = dryRun, LegacyCompanyId = 1 };
            var run = new OrderImportRun(_tenant, dryRun, legacyCompanyId: 1, report);
            var flow = new RentLinkImportFlow
            {
                Run = run,
                BlockSize = 2,
                Lines = new Dictionary<int, Guid> { [9001] = Id(9001), [9002] = Id(9002) },
                LoadBlock = (after, take, _) =>
                {
                    Loads.Add((after, take));
                    IReadOnlyList<RentUnlinkedPeriod> block = Stuck
                        ? [.. _periods.Take(take)]
                        : [.. _periods.Where(period => period.LegacyId > after).Take(take)];
                    return Task.FromResult(block);
                },
                Update = (periodIds, lineIds, _) =>
                {
                    Updates.Add([.. periodIds.Zip(lineIds)]);
                    return Task.FromResult(Changed ?? periodIds.Count);
                },
            };

            await flow.RunAsync(CancellationToken.None);
            return (report, run);
        }
    }
}
#endif
