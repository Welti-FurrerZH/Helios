#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Paket PE: Perioden, deren Position es im Altsystem nicht mehr gibt (Bericht Mietperioden 08.12.2026, Fehler E;
/// <see cref="InvoiceLegacyOrphanPeriods"/>). Eine solche Periode kommt an die Zeile derselben Rechnung, wenn die
/// Regeln genau eine ergeben; sonst bleibt sie mit Grund im Bericht. Jede Zuordnung steht als Paar «Periode → Zeile»
/// im Bericht, in jedem Lauf dieselbe. Alle Schlüssel, Mengen und Daten sind erfunden.
/// </summary>
public sealed partial class InvoiceImportFlowTests
{
    private const string NotTakenWithoutOrphan = "tblInvoiceItemPeriod nicht übernommen: Position fehlt im Altsystem";

    [Fact]
    public async Task PE_Verwaiste_Perioden_kommen_an_die_eindeutige_Zeile_ihrer_Rechnung_und_jede_andere_steht_mit_Grund_im_Bericht()
    {
        var run = await RunPeAsync();

        var draft = run.Invoices.Single(invoice => invoice.LegacyId == 60);
        PeriodKeys(draft).Should().BeEquivalentTo(new Dictionary<int, int[]>
        {
            [601] = [],
            [602] = [6001], // zwei Zeilen mit Artikel und Auftrag: nur 602 trägt Zeitraum und Menge
            [603] = [6003, 6007], // einzige Zeile mit dem Artikel; zwei verschiedene Mietkonto-Positionen
            [604] = [6040], // 6005 ist die überholte Vorgängerin der eigenen Periode derselben Mietkonto-Position
        });
        PeriodKeys(run.Invoices.Single(invoice => invoice.LegacyId == 61)).Should().BeEquivalentTo(new Dictionary<int, int[]>
        {
            [611] = [6103, 6104], // 6101, 6102 und 6104 derselben Mietkonto-Position: nur 6104 trägt Zeitraum und Menge der Zeile
        });

        var line = draft.Lines.Single(entry => entry.LegacyId == 602);
        line.Origin.Should().Be(InvoiceLineOrigin.RentAccount, "ohne die Periode galt die Zeile als von Hand erfasst");
        var period = line.Periods.Single();
        period.LegacyRentAccountLineId.Should().Be(891);
        period.Quantity.Should().Be(3m);
        period.DateFrom.Should().Be(new DateOnly(2025, 11, 1));
        period.DateTo.Should().Be(new DateOnly(2025, 11, 30));
        period.CreatedAt.Should().Be(OrderImportRun.ToOffset(new DateTime(2025, 11, 5, 8, 0, 0)), "Prüfangaben aus der Periode, nicht aus der Rechnung");

        var report = run.Report;
        report.Issues.Should().Contain(
            $"5 × {InvoiceImportFlow.OrphanReassigned} (intInvoiceItemPeriodID → intInvoiceDID: 6001 → 602, 6003 → 603, 6007 → 603, 6103 → 611, 6104 → 611).");
        report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.Ambiguous, "6002"));
        report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.NoLine, "6004, 6006, 6502"));
        report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.Superseded, "6005"));
        report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.SupersededByOrphan, "6101, 6102"));
        report.Issues.Should().Contain(NotTaken($"Rechnung nicht übernommen ({InvoiceImportFlow.BeforeYear})", "6201"));
        report.Issues.Should().Contain(NotTaken($"Rechnung nicht übernommen ({InvoiceImportFlow.InvoiceMissing})", "6301"));
        report.Issues.Should().Contain(NotTaken(InvoiceImportFlow.WithoutInvoice, "6901"));

        report.Counts[InvoiceImportFlow.OrphanAssigned].Should().Be(5);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.NoLine)].Should().Be(3);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.Ambiguous)].Should().Be(1);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.Superseded)].Should().Be(1);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.SupersededByOrphan)].Should().Be(2);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + $"Rechnung nicht übernommen ({InvoiceImportFlow.BeforeYear})"].Should().Be(1);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + $"Rechnung nicht übernommen ({InvoiceImportFlow.InvoiceMissing})"].Should().Be(1);
        report.Counts[InvoiceImportFlow.OrphanNotTakenCount + InvoiceImportFlow.WithoutInvoice].Should().Be(1);
        report.Counts[NotTakenWithoutOrphan].Should().Be(10, "Summe der nicht übernommenen Perioden ohne Position wie bisher");
        report.Counts["tblInvoiceItemPeriod nicht übernommen: " + InvoiceImportFlow.RowDeleted].Should().Be(1, "eine gelöschte verwaiste Periode bleibt gelöscht");
        report.Counts["tblInvoiceItemPeriod: übernommen"].Should().Be(7);
    }

    [Fact]
    public async Task PE_Zugeordnete_Perioden_zaehlen_fuer_die_Sperre_und_die_Pruefung_auf_Ueberschneidungen()
    {
        var run = await RunPeAsync();

        // Entwurf 60 hält 6001, 6003 und 6007 (zugeordnet) sowie 6040 (eigene) gegen eine zweite Rechnung.
        run.Report.Counts[InvoiceImportFlow.DraftPeriods].Should().Be(4);
        run.Report.Issues.Should().Contain(
            $"2 × {InvoiceImportFlow.DraftPeriodOverlapsBooked} (intInvoiceItemPeriodID: 6001, 6003).",
            "die verbuchte Rechnung 65 verrechnet die Mietkonto-Positionen 891 (Zeile) und 892 (Periode ohne Zeile, 6502) im selben Zeitraum");
    }

    [Fact]
    public async Task PE_Ein_zweiter_Lauf_erkennt_die_zugeordneten_Perioden_ueber_LegacyId_und_nennt_dieselbe_Zuordnung()
    {
        var first = await RunPeAsync();

        var second = await RunPeAsync(existing: first.Invoices, dryRun: false);

        second.Invoices.Should().BeEmpty();
        second.Report.Unchanged.Should().Be(3);
        second.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(5);
        second.Report.Counts.Should().NotContainKey(InvoiceImportFlow.OrphanAssigned);
        second.Report.Counts.Should().NotContainKey(InvoiceImportFlow.PeriodsRebuild);
        OrphanIssues(second.Report).Should().Equal(OrphanIssues(first.Report));
        second.Report.Counts[NotTakenWithoutOrphan].Should().Be(10);
    }

    [Fact]
    public async Task PE_Fehlt_einer_unberuehrten_Rechnung_eine_zugeordnete_Periode_wird_sie_mit_derselben_Id_neu_aufgebaut()
    {
        var first = await RunPeAsync();
        var before = first.Invoices.Single(invoice => invoice.LegacyId == 60);

        // Wie nach einem Lauf vor Fehler E: Die Rechnung trägt 6003 noch nicht.
        var second = await RunPeAsync(existing: first.Invoices, dryRun: false, adjustPeriods: (invoice, ids) => Change(invoice, 60, () => ids.Remove(6003)));

        second.Report.Updated.Should().Be(1);
        second.Report.Counts[InvoiceImportFlow.PeriodsRebuild].Should().Be(1);
        var rebuilt = second.Invoices.Should().ContainSingle().Subject;
        rebuilt.Id.Should().Be(before.Id);
        PeriodKeys(rebuilt).Should().BeEquivalentTo(PeriodKeys(before));
        second.Persisted.SelectMany(removeIds => removeIds).Should().Equal(before.Id.Value);
        second.Report.Counts[InvoiceImportFlow.OrphanAssigned].Should().Be(3);
        second.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(2);
        OrphanIssues(second.Report).Should().Equal(OrphanIssues(first.Report));

        // Trägt sie eine Periode, die heute nicht zuzuordnen ist, ebenso.
        var third = await RunPeAsync(existing: first.Invoices, dryRun: false, adjustPeriods: (invoice, ids) => Change(invoice, 60, () => ids.Add(6002)));

        third.Report.Updated.Should().Be(1);
        PeriodKeys(third.Invoices.Single()).Should().BeEquivalentTo(PeriodKeys(before));
    }

    [Fact]
    public async Task PE_Mit_rebuild_bleibt_die_Zuordnung_gleich()
    {
        var first = await RunPeAsync();

        var rebuilt = await RunPeAsync(existing: first.Invoices, dryRun: false, options: InvoiceImportOptions.Default with { Rebuild = true });

        rebuilt.Report.Updated.Should().Be(3);
        rebuilt.Invoices.Select(PeriodKeys).Should().BeEquivalentTo(first.Invoices.Select(PeriodKeys));
        PeriodValues(rebuilt).Should().Equal(PeriodValues(first));
        OrphanIssues(rebuilt.Report).Should().Equal(OrphanIssues(first.Report));
        rebuilt.Report.Counts[InvoiceImportFlow.OrphanAssigned].Should().Be(5);
    }

    [Fact]
    public async Task PE_Perioden_einer_im_neuen_System_geaenderten_Rechnung_stehen_mit_ihrem_Grund_im_Bericht()
    {
        var first = await RunPeAsync();
        ((IAuditStamp)first.Invoices.Single(invoice => invoice.LegacyId == 60)).SetModified(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "pbeispiel");

        var second = await RunPeAsync(existing: first.Invoices, dryRun: false);

        second.Report.NotUpdatedChanged.Should().Be(1);
        second.Report.Issues.Should().Contain(NotTaken($"Rechnung nicht übernommen ({InvoiceImportFlow.ChangedHere})", "6001, 6002, 6003, 6004, 6005, 6006, 6007"));
        second.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(2, "6103 und 6104 an der unveränderten Rechnung 61");
    }

    // ----- Regeln ohne Ablauf -----

    [Fact]
    public void PE_Regel_Ein_einziger_Kandidat_genuegt_auch_mit_anderem_Zeitraum_geloeschte_Zeilen_zaehlen_nicht()
    {
        var lines = new[] { PeLine(1, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 4m), PeLine(2, item: 52, isDeleted: true) };
        var orphans = new[] { PeOrphan(10, item: 52, from: "2025-03-01", to: "2025-03-31", quantity: 1m) };

        Match(lines, orphans).Should().Equal(new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Assigned, 1));
    }

    [Fact]
    public void PE_Regel_Bei_mehreren_Kandidaten_entscheiden_Zeitraum_und_Menge_zusammen()
    {
        var lines = new[]
        {
            PeLine(1, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 2m),
            PeLine(2, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 3m),
            PeLine(3, item: 52, from: "2025-02-01", to: "2025-02-28", quantity: 2m),
            PeLine(4, item: 53, from: "2025-03-01", to: "2025-03-31", quantity: 1m),
            PeLine(5, item: 53, from: "2025-03-01", to: "2025-03-31", quantity: 1m),
        };
        var orphans = new[]
        {
            PeOrphan(10, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 2m), // nur Zeile 1
            PeOrphan(11, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 5m), // Zeitraum ohne Menge
            PeOrphan(12, item: 52, from: "2025-03-01", to: "2025-03-31", quantity: 2m), // Menge ohne Zeitraum
            PeOrphan(13, item: 52, from: null, to: null, quantity: 3m), // ohne Datum: nicht sicher
            PeOrphan(14, item: 53, from: "2025-03-01", to: "2025-03-31", quantity: 1m), // zwei gleiche Zeilen
        };

        // Entscheid C-096 (4): Zwei gleichwertige Zeilen ohne eigene Perioden sind keine Mehrdeutigkeit mehr, 14 kommt an
        // die erste (Regel 6; früher mehrdeutig).
        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(12, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(13, InvoiceLegacyOrphanOutcome.Ambiguous, 0),
            new InvoiceLegacyOrphanMatch(14, InvoiceLegacyOrphanOutcome.Assigned, 4));
    }

    [Fact]
    public void PE_Regel_Ein_Auftrag_der_Periode_muss_passen_ohne_Auftrag_zaehlt_nur_der_Artikel()
    {
        var lines = new[] { PeLine(1, item: 52, order: 700), PeLine(2, item: 54, order: 700) };
        var orphans = new[]
        {
            PeOrphan(10, item: 52, order: 701),
            PeOrphan(11, item: 52),
            PeOrphan(12, item: 0),
            PeOrphan(13, item: 54, order: 700),
        };

        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.NoLine, 0),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(12, InvoiceLegacyOrphanOutcome.NoLine, 0),
            new InvoiceLegacyOrphanMatch(13, InvoiceLegacyOrphanOutcome.Assigned, 2));
    }

    [Fact]
    public void PE_Regel_Ueberholt_nur_bei_derselben_Mietkonto_Position_und_mehrere_verwaiste_einer_Position_ohne_passende_nehmen_keine()
    {
        var lines = new[] { PeLine(1, item: 52), PeLine(2, item: 53) };
        var linked = new Dictionary<int, IReadOnlyList<LegacyInvoiceLinePeriodRow>>
        {
            [1] = [PeOrphan(90, item: 52, rentAccount: 880)],
        };
        var orphans = new[]
        {
            PeOrphan(10, item: 52, rentAccount: 880), // dieselbe Position wie die eigene Periode: überholt
            PeOrphan(11, item: 52, rentAccount: 881), // eine andere Position darf dazu
            PeOrphan(20, item: 53, from: "2025-01-01", to: "2025-01-31", rentAccount: 882),
            PeOrphan(21, item: 53, from: "2025-01-16", to: "2025-02-15", rentAccount: 882),
            PeOrphan(22, item: 53, from: "2025-02-16", to: "2025-02-28", rentAccount: 882),
            PeOrphan(23, item: 53, from: null, to: null, rentAccount: 883),
            PeOrphan(24, item: 53, from: "2025-01-01", to: "2025-01-31", rentAccount: 883),
            PeOrphan(25, item: 53, from: "2025-01-01", to: "2025-01-31", rentAccount: 0), // ohne Mietkonto-Position: ohne diese Prüfung
            PeOrphan(26, item: 53, from: "2025-01-01", to: "2025-01-31", rentAccount: 0),
        };

        // Zeile 2 trägt keinen Zeitraum: Von mehreren verwaisten derselben Mietkonto-Position passt keine, auch 22 nicht,
        // die sich mit keiner anderen überschneidet (Nachprüfung PE, offen 1).
        InvoiceLegacyOrphanPeriods.Match(lines, orphans, lineId => linked.TryGetValue(lineId, out var own) ? own : []).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.Superseded, 1),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(20, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(21, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(22, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(23, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(24, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(25, InvoiceLegacyOrphanOutcome.Assigned, 2),
            new InvoiceLegacyOrphanMatch(26, InvoiceLegacyOrphanOutcome.Assigned, 2));
    }

    [Fact]
    public void PE_Regel_Gleiche_Eingabe_ergibt_unabhaengig_von_der_Reihenfolge_dieselbe_Zuordnung()
    {
        var lines = new[] { PeLine(1, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 2m), PeLine(2, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 3m) };
        var orphans = new[] { PeOrphan(11, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 3m), PeOrphan(10, item: 52, from: "2025-01-01", to: "2025-01-31", quantity: 2m) };

        Match(lines, orphans).Should().Equal(Match([.. Enumerable.Reverse(lines)], [.. Enumerable.Reverse(orphans)]));
        Match(lines, orphans).Select(match => match.PeriodId).Should().Equal(10, 11);
    }

    [Fact]
    public void PE_Der_Bericht_nennt_hoechstens_200_Paare_und_danach_die_Anzahl()
    {
        var pairs = Enumerable.Range(1, 201).Select(id => (PeriodId: 1000 + id, LineId: id)).Reverse();

        var text = InvoiceLegacyOrphanPeriods.DescribeAssignments("Periode neu zugeordnet", pairs);

        text.Should().StartWith("201 × Periode neu zugeordnet (intInvoiceItemPeriodID → intInvoiceDID: 1001 → 1, 1002 → 2, ");
        text.Should().EndWith("1200 → 200 … und 1 weitere).");
    }

    [Fact]
    public void PE_Die_Abfrage_der_Periodenschluessel_laesst_sich_nach_SQL_uebersetzen()
    {
        using var context = CreateContext();

        InvoiceImportStore.PeriodLegacyIdsQuery(context, _tenant, [Id(60), Id(61)]).ToQueryString()
            .Should().Contain("invoice_line_periods").And.Contain("legacy_id").And.Contain("invoice_id").And.Contain("tenant_id");
    }

    // ----- Aufbau -----

    /// <summary>
    /// Wie <see cref="RunAsync"/>, mit den Perioden-Schlüsseln der bestehenden Rechnungen
    /// (<see cref="InvoiceImportFlow.LoadPeriodLegacyIds"/>); <paramref name="adjustPeriods"/> verändert sie je Rechnung (alter
    /// Schlüssel) wie ein früherer Lauf, <paramref name="rejected"/> nennt Rechnungen (alter Schlüssel), deren Beleg
    /// <see cref="InvoiceImportFlow.CreateDocument"/> ablehnt. Ohne <paramref name="periodRows"/> bzw.
    /// <paramref name="lineRows"/> gelten <see cref="PePeriodRows"/> und <see cref="PeLineRows"/>.
    /// </summary>
    private async Task<FlowRun> RunPeAsync(
        IReadOnlyList<InvoiceDocument>? existing = null,
        bool dryRun = true,
        InvoiceImportOptions? options = null,
        Action<int, HashSet<int>>? adjustPeriods = null,
        IReadOnlyCollection<int>? rejected = null,
        List<Dictionary<string, object?>>? periodRows = null,
        Action<InvoiceImportFlow>? inspect = null,
        List<Dictionary<string, object?>>? lineRows = null)
    {
        var invoicePath = Write("tblInvoice.json", PeInvoiceRows());
        var linePath = Write("tblInvoiceDetail.json", lineRows ?? PeLineRows());
        var periodPath = Write("tblInvoiceItemPeriod.json", periodRows ?? PePeriodRows());

        using var context = CreateContext();
        var created = new List<InvoiceDocument>();
        context.ChangeTracker.Tracked += (_, args) =>
        {
            if (args.Entry.State == EntityState.Added && args.Entry.Entity is InvoiceDocument invoice)
            {
                created.Add(invoice);
            }
        };

        var known = existing ?? [];
        var persisted = new List<IReadOnlyCollection<Guid>>();
        var report = new OrderImportReport { Command = InvoiceImport.Command, DryRun = dryRun, LegacyCompanyId = 1 };
        var flow = new InvoiceImportFlow
        {
            Run = new OrderImportRun(_tenant, dryRun, legacyCompanyId: 1, report),
            Context = context,
            Targets = Targets(),
            Options = options ?? InvoiceImportOptions.Default,
            Today = new DateOnly(2026, 11, 26),
            BlockSize = 2,
            Known = known.ToDictionary(invoice => invoice.LegacyId!.Value, invoice => invoice.Id.Value),
            LoadExisting = (ids, _) => Task.FromResult(known.Where(invoice => ids.Contains(invoice.LegacyId!.Value)).ToList()),
            LoadPositions = (_, _) => Task.FromResult(new Dictionary<int, OrderReportPositionTarget>()),
            LoadAdvanceUse = (_, _) => Task.FromResult(new HashSet<Guid>()),
            LoadPeriodLegacyIds = (ids, _) =>
            {
                var periods = new Dictionary<Guid, HashSet<int>>();
                foreach (var invoice in known.Where(invoice => ids.Contains(invoice.Id.Value)))
                {
                    var keys = invoice.Lines.SelectMany(line => line.Periods).Select(period => period.LegacyId).OfType<int>().ToHashSet();
                    adjustPeriods?.Invoke(invoice.LegacyId!.Value, keys);
                    periods[invoice.Id.Value] = keys;
                }

                return Task.FromResult(periods);
            },
            CreateDocument = data => rejected?.Contains(data.LegacyId) == true
                ? throw new ArgumentException("abgelehnt (Test)")
                : InvoiceDocument.ImportLegacy(data),
            Persist = (removeIds, _) =>
            {
                persisted.Add([.. removeIds]);
                return Task.CompletedTask;
            },
        };

        await flow.RunAsync(invoicePath, linePath, periodPath, CancellationToken.None);
        inspect?.Invoke(flow);

        context.ChangeTracker.Entries().Should().BeEmpty("nach jedem Block ist der Kontext leer");
        return new FlowRun(report, created, persisted);
    }

    /// <summary>Ändert die Perioden-Schlüssel nur der genannten Rechnung (alter Schlüssel).</summary>
    private static void Change(int invoice, int wanted, Action change)
    {
        if (invoice == wanted)
        {
            change();
        }
    }

    /// <summary>
    /// Entwurf 60 und verbuchte Rechnung 61 (übernommen), verbuchte Rechnung 62 vor dem Stichjahr, verbuchte
    /// Rechnung 65 mit einer eigenen Periode der Mietkonto-Position 891 (wie 6001) und einer Periode ohne Zeile der
    /// Position 892 (wie 6003). Rechnung 63 fehlt im Export; 6901 nennt keine Rechnung.
    /// </summary>
    private static List<Dictionary<string, object?>> PeInvoiceRows() =>
    [
        With(InvoiceRow(60, 0, 35, "2025-11-20 00:00:00"), ("dtmPeriodEndDate", "2025-11-30 00:00:00")),
        With(InvoiceRow(61, 1_200_061, 45, "2025-11-21 00:00:00"), ("dtmPeriodEndDate", "2025-11-30 00:00:00")),
        With(InvoiceRow(62, 1_100_062, 45, "2019-11-22 00:00:00"), ("dtmPeriodEndDate", "2019-11-30 00:00:00")),
        With(InvoiceRow(65, 1_200_065, 45, "2025-12-01 00:00:00"), ("dtmPeriodEndDate", "2025-11-30 00:00:00")),
    ];

    private static List<Dictionary<string, object?>> PeLineRows() =>
    [
        Dated(LineRow(601, 60, item: 52, order: 700, quantity: "2.00", factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
        Dated(LineRow(602, 60, item: 52, order: 700, quantity: "3.00", factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
        LineRow(603, 60, item: 50),
        Dated(LineRow(604, 60, item: 51, factor: "1.00", isRent: true), "2025-11-01 00:00:00", "2025-11-30 00:00:00"),
        Dated(LineRow(611, 61, item: 52, factor: "0.50", isRent: true), "2025-11-16 00:00:00", "2025-11-30 00:00:00"),
        Dated(LineRow(621, 62, item: 52, factor: "1.00", isRent: true), "2019-11-01 00:00:00", "2019-11-30 00:00:00"),
        Dated(LineRow(651, 65, item: 52, factor: "0.50", isRent: true), "2025-11-16 00:00:00", "2025-11-30 00:00:00"),
    ];

    private static List<Dictionary<string, object?>> PePeriodRows() =>
    [
        PeOrphanRow(6001, 60, item: 52, order: 700, quantity: "3.00", rentAccount: 891),
        PeOrphanRow(6002, 60, item: 52, order: 700, quantity: "5.00", rentAccount: 893),
        PeOrphanRow(6003, 60, item: 50, order: 0, quantity: "1.00", rentAccount: 892),
        PeOrphanRow(6004, 60, item: 59, order: 0, quantity: "1.00", rentAccount: 0),
        PeOrphanRow(6005, 60, item: 51, order: 0, quantity: "1.00", rentAccount: 895),
        PeOrphanRow(6006, 60, item: 52, order: 701, quantity: "3.00", rentAccount: 894),
        PeOrphanRow(6007, 60, item: 50, order: 0, quantity: "1.00", rentAccount: 896, from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"),
        Rent(With(PeriodRow(6040, 604, period: "1", quantity: "1.00", from: "2025-11-01 00:00:00", to: "2025-11-30 00:00:00"), ("intInvoiceID", 60), ("intItemID", 51)), 895),

        // 611 trägt 16.–30.11. mit Menge 1 wie 6104; 6101 und 6102 sind deren Vorgängerinnen (Miete neu ermittelt).
        PeOrphanRow(6101, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 896, from: "2025-10-01 00:00:00", to: "2025-10-31 00:00:00"),
        PeOrphanRow(6102, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 896, from: "2025-10-16 00:00:00", to: "2025-11-15 00:00:00"),
        PeOrphanRow(6103, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 897),
        PeOrphanRow(6104, 61, item: 52, order: 0, quantity: "1.00", rentAccount: 896, from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00"),
        PeOrphanRow(6201, 62, item: 52, order: 0, quantity: "1.00", rentAccount: 898, from: "2019-11-01 00:00:00", to: "2019-11-30 00:00:00"),
        PeOrphanRow(6301, 63, item: 52, order: 0, quantity: "1.00", rentAccount: 899),
        PeOrphanRow(6401, 60, item: 52, order: 700, quantity: "3.00", rentAccount: 891, dbStatus: "D"),
        Rent(With(PeriodRow(6501, 651, period: "1", quantity: "1.00", from: "2025-11-16 00:00:00", to: "2025-11-30 00:00:00"), ("intInvoiceID", 65)), 891),
        PeOrphanRow(6502, 65, item: 59, order: 0, quantity: "1.00", rentAccount: 892),
        PeOrphanRow(6901, 0, item: 52, order: 0, quantity: "1.00", rentAccount: 0),
    ];

    /// <summary>Eine Periode, deren Position (<c>intInvoiceDID</c>) es im Altsystem nicht mehr gibt.</summary>
    private static Dictionary<string, object?> PeOrphanRow(
        int id,
        int invoice,
        int item,
        int order,
        string quantity,
        int rentAccount,
        string from = "2025-11-01 00:00:00",
        string to = "2025-11-30 00:00:00",
        string dbStatus = "U") =>
        Rent(
            With(
                PeriodRow(id, 90_000 + id, period: "1", quantity: quantity, from: from, to: to, dbStatus: dbStatus, isLineMissing: true),
                ("intInvoiceID", invoice),
                ("intItemID", item),
                ("intOrderID", order),
                ("dtmCreatedDate", "2025-11-05 08:00:00")),
            rentAccount);

    private static LegacyInvoiceLineRow PeLine(
        int id,
        int item,
        int order = 0,
        string? from = null,
        string? to = null,
        decimal quantity = 1m,
        bool isDeleted = false,
        decimal price = 0m,
        int orderPosition = 0,
        int task = 0) => new()
    {
        Id = id,
        InvoiceId = 1,
        ItemId = item,
        OrderId = order,
        OrderPositionId = orderPosition,
        TaskId = task,
        Quantity = quantity,
        UnitPrice = price,
        NetAmount = price * quantity,
        GrossAmount = price * quantity,
        DateFrom = from is null ? null : DateTime.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
        DateTo = to is null ? null : DateTime.Parse(to, System.Globalization.CultureInfo.InvariantCulture),
        IsDeleted = isDeleted,
    };

    private static LegacyInvoiceLinePeriodRow PeOrphan(
        int id,
        int item,
        int order = 0,
        string? from = "2025-01-01",
        string? to = "2025-01-31",
        decimal quantity = 1m,
        int rentAccount = 880,
        decimal period = 1m,
        bool isFinalInvoice = false) => new()
        {
            Id = id,
            InvoiceId = 1,
            LineId = 99_000 + id,
            IsLineMissing = true,
            ItemId = item,
            OrderId = order,
            RentAccountLineId = rentAccount,
            Quantity = quantity,
            Period = period,
            IsFinalInvoice = isFinalInvoice,
            DateFrom = from is null ? null : DateTime.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
            DateTo = to is null ? null : DateTime.Parse(to, System.Globalization.CultureInfo.InvariantCulture),
        };

    private static IReadOnlyList<InvoiceLegacyOrphanMatch> Match(IReadOnlyList<LegacyInvoiceLineRow> lines, IReadOnlyList<LegacyInvoiceLinePeriodRow> orphans) =>
        InvoiceLegacyOrphanPeriods.Match(lines, orphans, _ => []);

    private static string NotTaken(InvoiceLegacyOrphanOutcome outcome, string ids) => NotTaken(InvoiceLegacyOrphanPeriods.Reason(outcome), ids);

    private static string NotTaken(string reason, string ids) =>
        $"{ids.Split(", ").Length} × {InvoiceImportFlow.OrphanNotTaken}{reason} (intInvoiceItemPeriodID: {ids}).";

    /// <summary>Je Zeile (alter Schlüssel) die alten Schlüssel ihrer Perioden, aufsteigend.</summary>
    private static Dictionary<int, int[]> PeriodKeys(InvoiceDocument invoice) =>
        invoice.Lines.ToDictionary(
            line => line.LegacyId!.Value,
            line => line.Periods.Select(period => period.LegacyId!.Value).Order().ToArray());

    private static List<string> OrphanIssues(OrderImportReport report) =>
    [
        .. report.Issues.Where(issue =>
            issue.Contains(InvoiceImportFlow.OrphanReassigned, StringComparison.Ordinal)
            || issue.Contains(InvoiceImportFlow.OrphanNotTaken, StringComparison.Ordinal)
            || issue.Contains(InvoiceImportFlow.DraftOrphanNotLocked, StringComparison.Ordinal)),
    ];
}
#endif
