#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Der Ablauf des Befehls «rent-accounts» ohne Datenbank (Paket MU; Entwurf Mietkonto 7.2 bis 7.4, 7.6):
/// beide Exporte liegen als Dateien vor, die Nachschlagetabellen kommen aus dem Test, gespeichert wird
/// nichts (Probelauf) bzw. nur in eine Liste. Geprüft werden Zusammenlegen doppelter Konten, Zuordnung,
/// Ersatzwerte, Zählung je Grund und die Wiederholbarkeit. Alle Nummern sind frei erfunden.
/// </summary>
public sealed class RentAccountImportFlowTests : IDisposable
{
    private static readonly Guid _tenant = Id(1);
    private static readonly Guid _customer300 = Id(300);
    private static readonly Guid _department15 = Id(15);
    private static readonly Guid _branch3 = Id(3);
    private static readonly Guid _item50 = Id(50);
    private static readonly Guid _item51 = Id(51);
    private static readonly Guid _item52 = Id(52);
    private static readonly Guid _order700 = Id(700);
    private static readonly Guid _order702 = Id(702);
    private static readonly Guid _task800 = Id(800);
    private static readonly Guid _task801 = Id(801);
    private static readonly Guid _task820 = Id(820);
    private static readonly Guid _position7000 = Id(7000);
    private static readonly Guid _dossier500 = Id(500);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-rent-mu-" + Guid.NewGuid().ToString("N"));

    public RentAccountImportFlowTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Doppelte_Konten_werden_zusammengelegt_und_jede_Position_gezaehlt()
    {
        var (flow, report, _) = await RunAsync(dryRun: true);

        flow.CreatedAccounts.Should().HaveCount(2);
        var rent = flow.CreatedAccounts.Single(account => account.Kind == RentAccountKind.Rent);
        rent.LegacyId.Should().Be(10, "das Konto mit dem kleinsten Schlüssel bleibt");
        rent.CustomerId.Should().Be(_customer300);
        rent.DepartmentId.Should().Be(_department15);
        rent.TenantId.Should().Be(_tenant);
        var storage = flow.CreatedAccounts.Single(account => account.Kind == RentAccountKind.CustomerStorage);
        storage.LegacyId.Should().Be(20);

        flow.CreatedLines.Select(line => line.LegacyId).Should().BeEquivalentTo(new int?[] { 9001, 9002, 9003 });
        flow.CreatedLines.Single(line => line.LegacyId == 9002).AccountId.Should().Be(rent.Id, "Konto 30 ist mit 10 zusammengelegt");

        report.SourceRows.Should().Be(17);
        report.OtherCompany.Should().Be(1);
        report.Imported.Should().Be(5);
        report.Unchanged.Should().Be(1);
        report.SkippedDeleted.Should().Be(4);
        report.NotImported.Should().Be(2);
        report.Failed.Should().Be(4);
        report.Batches.Should().Be(0, "im Probelauf wird nichts gespeichert");
        report.Counts["Konto zusammengelegt (gleicher Kunde und Art; Positionen am Konto mit dem kleinsten Schlüssel)"].Should().Be(1);
        report.Counts["Position nicht übernommen: " + RentAccountImportFlow.AccountDeleted].Should().Be(1);
        report.Counts["Position nicht übernommen: " + RentAccountImportFlow.OrderMissing].Should().Be(1);
        report.Counts["Position nicht übernommen: " + RentAccountImportFlow.ItemMissing].Should().Be(1);
        report.Counts["Position nicht übernommen: " + RentAccountImportFlow.CustomerUnknown].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("Konto zusammengelegt mit 10", StringComparison.Ordinal));
        report.Issues.Should().Contain($"Positionen nicht übernommen ({RentAccountImportFlow.AccountDeleted}): 1, Saldo-Summe 2.00.");
    }

    [Fact]
    public async Task Eine_Position_traegt_Auftrag_Etappe_Position_Mengen_und_Bezuege()
    {
        var (flow, _, _) = await RunAsync(dryRun: true);

        var line = flow.CreatedLines.Single(l => l.LegacyId == 9001);
        line.OrderId.Should().Be(_order700);
        line.TaskId.Should().Be(_task800);
        line.PositionId.Should().Be(_position7000);
        line.OrderNumber.Should().Be(1_000_700);
        line.DossierId.Should().Be(_dossier500);
        line.DossierNumber.Should().Be(250_000_500L);
        line.DepartmentId.Should().Be(_department15);
        line.BranchId.Should().Be(_branch3);
        line.Quantity.Should().Be(10m);
        line.ReturnedQuantity.Should().Be(4m);
        line.Balance.Should().Be(6m);
        line.ItemId.Should().Be(_item50);
        line.ItemGroupTypeNumber.Should().Be(1);
        line.IsWarehouseRent.Should().BeFalse();
        line.EnteredAt.Should().Be(new DateTimeOffset(2025, 1, 10, 9, 0, 0, TimeSpan.FromHours(1)));
        line.LegacyBilledThrough.Should().Be(new DateOnly(2025, 3, 31));
        line.IsClosed.Should().BeFalse();
        line.TenantId.Should().Be(_tenant);
    }

    [Fact]
    public async Task Fehlende_Etappe_Dossier_und_Artikelgruppe_nehmen_die_Ersatzwerte()
    {
        var (flow, report, _) = await RunAsync(dryRun: true);

        var merged = flow.CreatedLines.Single(l => l.LegacyId == 9002);
        merged.TaskId.Should().Be(_task801, "die Etappe fehlt: erste nicht gelöschte Etappe des Auftrags");
        merged.PositionId.Should().BeNull();
        merged.EnteredAt.Should().Be(new DateTimeOffset(2025, 2, 1, 8, 0, 0, TimeSpan.FromHours(1)), "Eingang leer: Erstelldatum");

        var storage = flow.CreatedLines.Single(l => l.LegacyId == 9003);
        storage.ItemId.Should().Be(_item51);
        storage.ItemGroupTypeNumber.Should().Be(2, "der Artikel hat im neuen System keine Gruppe: Art aus dem Export");
        storage.IsWarehouseRent.Should().BeTrue();
        storage.DossierNumber.Should().Be(250_000_999L, "das Dossier fehlt im neuen System: Nummer aus dem Export");
        storage.DepartmentId.Should().Be(_department15, "ohne Bereich an der Position: der des Auftrags");
        storage.IsClosed.Should().BeTrue();
        storage.ClosedReason.Should().Be(RentCloseReason.Legacy);

        report.Counts["Artikel ohne Gruppe im neuen System; Art und Lagermiete aus dem Export"].Should().Be(1);
        report.Counts["Dossiernummer aus dem Export (Dossier im neuen System fehlt)"].Should().Be(1);
        report.Counts["Eingang leer; Erstelldatum übernommen"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.Contains("Menge oder Rücknahme weicht von den Summen des Journals ab", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("erste Etappe des Auftrags übernommen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ausserhalb_des_Probelaufs_wird_je_Block_gespeichert()
    {
        var (flow, report, saved) = await RunAsync(dryRun: false);

        saved.Accounts.Should().HaveCount(2);
        saved.Lines.Select(line => line.LegacyId).Should().BeEquivalentTo(new int?[] { 9001, 9002, 9003 });
        report.Batches.Should().Be(1);
        flow.CreatedLines.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_haengt_an_die_uebernommenen_Konten_und_legt_nichts_neu_an()
    {
        var rent = RentAccountId.New();
        var storage = RentAccountId.New();
        var existing = new RentExistingAccounts(
            new Dictionary<int, RentAccountId> { [10] = rent, [20] = storage },
            new HashSet<int>(),
            new Dictionary<(Guid, RentAccountKind), RentAccountId>
            {
                [(_customer300, RentAccountKind.Rent)] = rent,
                [(_customer300, RentAccountKind.CustomerStorage)] = storage,
            });

        var (flow, report, _) = await RunAsync(dryRun: true, existing, existingLines: Existing(
            (9001, new DateOnly(2025, 3, 31)), (9002, null), (9003, null), (9008, null)));

        flow.CreatedAccounts.Should().BeEmpty();
        flow.CreatedLines.Should().BeEmpty();
        flow.BilledThroughChanges.Should().BeEmpty("«fakturiert bis» stimmt schon");
        report.Imported.Should().Be(0);
        report.Updated.Should().Be(0);
        report.Unchanged.Should().Be(2 + 4);
    }

    // ----- «fakturiert bis» (Prüfbericht Mietperioden, Fehler A bis C); Daten und Mengen frei erfunden -----

    [Fact]
    public async Task Fakturiert_bis_mitten_im_Halbmonat_wird_mit_Nachweis_der_Zeile_auf_das_Zellende_gesetzt()
    {
        var (flow, report) = await RunBilledAsync(
            Line(9101, 10, item: 50, order: 700, task: 800, quantity: 4m,
                lastDateTo: "2027-07-04T00:00:00", lineFrom: "2027-07-01T00:00:00", lineFactor: 0.5m));

        flow.CreatedLines.Single().LegacyBilledThrough.Should().Be(new DateOnly(2027, 7, 15), "die Zeile hat den Halbmonat 01.–15.07. ganz bezahlt");
        report.Issues.Should().Contain($"1 × {RentAccountImportFlow.BilledThroughMovedToCellEnd}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9101).");
    }

    [Fact]
    public async Task Fakturiert_bis_mitten_im_Monat_ohne_Nachweis_bleibt_und_wird_gemeldet()
    {
        var (flow, report) = await RunBilledAsync(
            Line(9102, 10, item: 52, order: 700, task: 800, quantity: 7m,
                lastDateTo: "2027-06-12T00:00:00", lineFrom: "2027-05-13T00:00:00", lineFactor: 1m),
            Line(9103, 10, item: 52, order: 700, task: 800, quantity: 7m,
                lastDateTo: "2027-06-12T00:00:00", lineFrom: "2027-06-01T00:00:00", lineFactor: 1m),
            Line(9117, 10, item: 52, order: 700, task: 800, quantity: 7m,
                lastDateTo: "2027-06-12T00:00:00", lineFrom: "2027-06-01T00:00:00"));

        flow.CreatedLines.Single(line => line.LegacyId == 9102).LegacyBilledThrough.Should().Be(
            new DateOnly(2027, 6, 12), "Lagermiete: der Faktor 1 bezahlt nicht Mai und Juni");
        flow.CreatedLines.Single(line => line.LegacyId == 9103).LegacyBilledThrough.Should().Be(new DateOnly(2027, 6, 30));
        flow.CreatedLines.Single(line => line.LegacyId == 9117).LegacyBilledThrough.Should().Be(
            new DateOnly(2027, 6, 12), "ohne Faktor (Zeile einer anderen Position: der Export liefert keinen) ist nichts nachgewiesen");
        report.Issues.Should().Contain($"2 × {RentAccountImportFlow.BilledThroughMidCellKept}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9102, 9117).");
        report.Issues.Should().Contain($"1 × {RentAccountImportFlow.BilledThroughMovedToCellEnd}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9103).");
    }

    [Fact]
    public async Task Ein_Ersatzdatum_wird_je_Position_gemeldet()
    {
        var (flow, report) = await RunBilledAsync(
            Line(9104, 10, item: 52, order: 700, task: 800, quantity: 6m,
                lastDateTo: "2027-01-31T00:00:00", lastDateToFallback: true, undatedPeriods: 2),
            Line(9105, 10, item: 52, order: 700, task: 800, quantity: 6m, closed: true,
                lastDateTo: "2026-10-31T00:00:00", undatedPeriods: 1));

        flow.CreatedLines.Single(line => line.LegacyId == 9104).LegacyBilledThrough.Should().Be(new DateOnly(2027, 1, 31));
        report.Issues.Should().Contain($"1 × {RentAccountImportFlow.BilledThroughFromFallback}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9104).");
        report.Issues.Should().Contain($"1 × {RentAccountImportFlow.UndatedPeriodCounted}{RentAccountImportFlow.ClosedSuffix} (intRentAccountDID: 9105).");
    }

    [Fact]
    public async Task Ein_Entwurf_mit_spaeterem_bis_zaehlt_nicht_und_wird_gemeldet()
    {
        var (flow, report) = await RunBilledAsync(
            Line(9106, 10, item: 50, order: 700, task: 800, quantity: 8m,
                lastDateTo: "2026-10-31T00:00:00", unbookedTo: "2039-06-30T00:00:00"),
            Line(9107, 10, item: 50, order: 700, task: 800, quantity: 8m, unbookedTo: "2027-04-30T00:00:00"),
            Line(9108, 10, item: 50, order: 700, task: 800, quantity: 8m,
                lastDateTo: "2027-05-31T00:00:00", unbookedTo: "2027-03-31T00:00:00"));

        flow.CreatedLines.Single(line => line.LegacyId == 9106).LegacyBilledThrough.Should().Be(new DateOnly(2026, 10, 31));
        flow.CreatedLines.Single(line => line.LegacyId == 9107).LegacyBilledThrough.Should().BeNull("nur ein Entwurf: nie fakturiert");
        report.Issues.Should().Contain($"2 × {RentAccountImportFlow.UnbookedLater}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9106, 9107).");
        report.Issues.Should().NotContain(issue => issue.Contains("Entwurf (oder ", StringComparison.Ordinal) && issue.Contains("9108", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Perioden_einer_anderen_Firma_werden_je_Position_gemeldet()
    {
        var (flow, report) = await RunBilledAsync(
            Line(9118, 10, item: 50, order: 700, task: 800, quantity: 8m, lastDateTo: "2027-05-31T00:00:00", otherCompanyPeriods: 3),
            Line(9119, 10, item: 50, order: 700, task: 800, quantity: 8m, lastDateTo: "2027-05-31T00:00:00"));

        flow.CreatedLines.Single(line => line.LegacyId == 9118).LegacyBilledThrough.Should().Be(new DateOnly(2027, 5, 31), "der Export zählt sie schon nicht");
        report.Issues.Should().Contain($"1 × {RentAccountImportFlow.OtherCompanyPeriods}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9118).");
    }

    [Fact]
    public async Task Ein_bis_mehr_als_24_Monate_nach_dem_Stichtag_bleibt_und_wird_gemeldet()
    {
        var (flow, report) = await RunBilledAsync(
            Line(9109, 10, item: 52, order: 700, task: 800, quantity: 2m, lastDateTo: "2029-03-31T00:00:00"),
            Line(9110, 10, item: 52, order: 700, task: 800, quantity: 2m, lastDateTo: "2029-01-31T00:00:00"));

        flow.CreatedLines.Single(line => line.LegacyId == 9109).LegacyBilledThrough.Should().Be(new DateOnly(2029, 3, 31));
        report.Issues.Should().Contain($"1 × {RentAccountImportFlow.BilledThroughFarFuture}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9109).");
    }

    [Fact]
    public async Task Ein_weiterer_Lauf_fuehrt_fakturiert_bis_uebernommener_Positionen_nach()
    {
        var existing = Existing((9111, new DateOnly(2039, 6, 30)), (9112, new DateOnly(2027, 5, 31)), (9113, new DateOnly(2027, 3, 31)));
        var lines = new[]
        {
            Line(9111, 10, item: 50, order: 700, task: 800, quantity: 8m, lastDateTo: "2026-10-31T00:00:00", unbookedTo: "2039-06-30T00:00:00"),
            Line(9112, 10, item: 50, order: 700, task: 800, quantity: 8m, lastDateTo: "2027-05-31T00:00:00"),
            Line(9113, 10, item: 50, order: 700, task: 800, quantity: 8m, lastDateTo: "2027-05-31T00:00:00", deleted: true),
        };

        var (dry, dryReport) = await RunBilledAsync(dryRun: true, existing, lines);
        var (_, report) = await RunBilledAsync(dryRun: false, existing, lines);

        dry.CreatedLines.Should().BeEmpty();
        dry.BilledThroughChanges.Should().ContainSingle().Which.Should().Be(new RentBilledThroughChange(Id(9111 + 100_000), new DateOnly(2026, 10, 31)));
        dryReport.Updated.Should().Be(1);
        dryReport.Unchanged.Should().Be(1 + 2, "das Konto, 9112 unverändert und die im Altsystem gelöschte 9113");
        dryReport.Counts[RentAccountImportFlow.BilledThroughUpdated].Should().Be(1);
        dryReport.Issues.Should().Contain(issue => issue.StartsWith("1 × " + RentAccountImportFlow.UnbookedLater, StringComparison.Ordinal));
        _updates.Should().ContainSingle().Which.Should().Be(new RentBilledThroughChange(Id(9111 + 100_000), new DateOnly(2026, 10, 31)));
        report.Batches.Should().Be(1);
    }

    [Fact]
    public async Task Eine_im_neuen_System_geloeschte_Position_bleibt_unberuehrt()
    {
        var existing = new Dictionary<int, RentImportExistingLine>
        {
            [9114] = Existing(9114, new DateOnly(2027, 3, 31), deleted: true),
        };
        var lines = new[]
        {
            Line(9114, 10, item: 50, order: 700, task: 800, quantity: 8m,
                lastDateTo: "2027-07-04T00:00:00", lineFrom: "2027-07-01T00:00:00", lineFactor: 0.5m, unbookedTo: "2039-06-30T00:00:00"),
        };

        var (dry, dryReport) = await RunBilledAsync(dryRun: true, existing, lines);
        var (_, report) = await RunBilledAsync(dryRun: false, existing, lines);

        dry.CreatedLines.Should().BeEmpty();
        dry.BilledThroughChanges.Should().BeEmpty();
        dryReport.Updated.Should().Be(0);
        dryReport.Unchanged.Should().Be(1 + 1, "das Konto und die gelöschte Position");
        dryReport.Counts[RentAccountImportFlow.LineDeletedHere + "; unberührt"].Should().Be(1);
        dryReport.Counts.Should().NotContainKey(RentAccountImportFlow.BilledThroughUpdated);
        dryReport.Issues.Should().NotContain(issue => issue.Contains("9114", StringComparison.Ordinal), "eine unberührte Position ergibt keine Befunde zu «fakturiert bis»");
        _updates.Should().BeEmpty();
        report.Batches.Should().Be(0);
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_nach_der_Verschiebung_auf_das_Zellende_aendert_nichts()
    {
        var lines = new[]
        {
            Line(9115, 10, item: 50, order: 700, task: 800, quantity: 4m,
                lastDateTo: "2027-07-04T00:00:00", lineFrom: "2027-07-01T00:00:00", lineFactor: 0.5m),
            Line(9116, 10, item: 52, order: 700, task: 800, quantity: 4m,
                lastDateTo: "2027-05-12T00:00:00", lineFrom: "2027-05-01T00:00:00", lineFactor: 1m),
        };

        var (first, _) = await RunBilledAsync(dryRun: true, Existing(), lines);
        var existing = first.CreatedLines.ToDictionary(
            line => line.LegacyId!.Value,
            line => new RentImportExistingLine(line.Id.Value, line.LegacyBilledThrough, line.IsWarehouseRent, IsDeleted: false));
        var (second, report) = await RunBilledAsync(dryRun: true, existing, lines);

        existing[9115].LegacyBilledThrough.Should().Be(new DateOnly(2027, 7, 15));
        existing[9116].LegacyBilledThrough.Should().Be(new DateOnly(2027, 5, 31), "Lagermiete: Monatsende");
        second.CreatedLines.Should().BeEmpty();
        second.BilledThroughChanges.Should().BeEmpty("der zweite Lauf ergibt dasselbe Zellende");
        report.Updated.Should().Be(0);
        report.Unchanged.Should().Be(1 + 2);
    }

    [Fact]
    public async Task Eine_uebernommene_Lagermiete_wird_im_Monatsraster_nachgefuehrt()
    {
        var existing = new Dictionary<int, RentImportExistingLine>
        {
            [9116] = Existing(9116, new DateOnly(2027, 4, 30), warehouseRent: true),
            [9120] = Existing(9120, new DateOnly(2027, 4, 30)),
        };
        var lines = new[]
        {
            Line(9116, 10, item: 52, order: 700, task: 800, quantity: 4m,
                lastDateTo: "2027-05-12T00:00:00", lineFrom: "2027-05-01T00:00:00", lineFactor: 1m),
            Line(9120, 10, item: 50, order: 700, task: 800, quantity: 4m,
                lastDateTo: "2027-05-12T00:00:00", lineFrom: "2027-05-01T00:00:00", lineFactor: 1m),
        };

        var (flow, report) = await RunBilledAsync(dryRun: true, existing, lines);

        flow.BilledThroughChanges.Should().BeEquivalentTo(new[]
        {
            new RentBilledThroughChange(Id(9116 + 100_000), new DateOnly(2027, 5, 31)),
            new RentBilledThroughChange(Id(9120 + 100_000), new DateOnly(2027, 5, 15)),
        }, "das Raster kommt aus der übernommenen Position: Lagermiete Monat, sonst Halbmonat");
        report.Updated.Should().Be(2);
        report.Issues.Should().Contain($"2 × {RentAccountImportFlow.BilledThroughMovedToCellEnd}{RentAccountImportFlow.OpenSuffix} (intRentAccountDID: 9116, 9120).");
    }

    [Fact]
    public async Task Ein_im_neuen_System_geloeschtes_Konto_bleibt_unberuehrt()
    {
        var rent = RentAccountId.New();
        var existing = new RentExistingAccounts(
            new Dictionary<int, RentAccountId> { [10] = rent },
            new HashSet<int> { 10 },
            new Dictionary<(Guid, RentAccountKind), RentAccountId>());

        var (flow, report, _) = await RunAsync(dryRun: true, existing);

        flow.CreatedAccounts.Should().ContainSingle().Which.LegacyId.Should().Be(20, "das Doppel 30 legt das gelöschte Konto 10 nicht neu an");
        flow.CreatedLines.Should().NotContain(line => line.LegacyId == 9001 || line.LegacyId == 9002);
        report.Counts[RentAccountImportFlow.AccountDeletedHere + "; unberührt"].Should().Be(1);
        report.Counts[RentAccountImportFlow.AccountDeletedHere + " (gleicher Kunde und Art); nicht übernommen"].Should().Be(1);
        report.Counts["Position nicht übernommen: " + RentAccountImportFlow.AccountDeletedHere].Should().Be(5, "9001, 9002, 9005, 9006, 9007");
    }

    [Fact]
    public async Task Doppelte_Schluessel_im_Export_der_Konten_brechen_ab()
    {
        var accounts = Write("accounts.json", [Account(10, 300, 1), Account(10, 300, 2)]);
        var lines = Write("lines.json", []);
        var flow = Flow(dryRun: true, Empty(), Existing(), new List<RentAccount>(), new List<RentAccountLine>());

        var act = () => flow.RunAsync(accounts, lines, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*intRentAccountID*");
    }

    // ----- Hilfen -----

    /// <summary>Stichtag der Läufe in diesen Tests.</summary>
    private static readonly DateOnly _keyDate = new(2027, 2, 10);

    private readonly List<RentBilledThroughChange> _updates = [];

    private sealed record Saved(List<RentAccount> Accounts, List<RentAccountLine> Lines);

    private Task<(RentAccountImportFlow Flow, OrderImportReport Report)> RunBilledAsync(params Dictionary<string, object?>[] lines) =>
        RunBilledAsync(dryRun: true, Existing(), lines);

    /// <summary>Ein Konto (10, Miete) und die genannten Positionen; Stichtag <see cref="_keyDate"/>.</summary>
    private async Task<(RentAccountImportFlow Flow, OrderImportReport Report)> RunBilledAsync(
        bool dryRun,
        IReadOnlyDictionary<int, RentImportExistingLine> existingLines,
        IReadOnlyList<Dictionary<string, object?>> lines)
    {
        var accounts = Write("accounts.json", [Account(10, 300, 1)]);
        var linePath = Write("lines.json", [.. lines]);
        var rent = RentAccountId.New();
        var existing = existingLines.Count == 0
            ? Empty()
            : new RentExistingAccounts(
                new Dictionary<int, RentAccountId> { [10] = rent },
                new HashSet<int>(),
                new Dictionary<(Guid, RentAccountKind), RentAccountId> { [(_customer300, RentAccountKind.Rent)] = rent });
        var flow = Flow(dryRun, existing, existingLines, [], []);
        await flow.RunAsync(accounts, linePath, CancellationToken.None);
        return (flow, flow.Run.Report);
    }

    /// <summary>Bereits übernommene Positionen (Halbmonat, nicht gelöscht) mit ihrem heutigen «fakturiert bis»; Id = alter Schlüssel + 100'000.</summary>
    private static Dictionary<int, RentImportExistingLine> Existing(params (int LegacyId, DateOnly? BilledThrough)[] lines) =>
        lines.ToDictionary(line => line.LegacyId, line => Existing(line.LegacyId, line.BilledThrough));

    /// <summary>Eine bereits übernommene Position; Id = alter Schlüssel + 100'000.</summary>
    private static RentImportExistingLine Existing(int legacyId, DateOnly? billedThrough, bool warehouseRent = false, bool deleted = false) =>
        new(Id(legacyId + 100_000), billedThrough, warehouseRent, deleted);

    private async Task<(RentAccountImportFlow Flow, OrderImportReport Report, Saved Saved)> RunAsync(
        bool dryRun,
        RentExistingAccounts? existing = null,
        IReadOnlyDictionary<int, RentImportExistingLine>? existingLines = null)
    {
        var accounts = Write("accounts.json",
        [
            Account(30, 300, 1),
            Account(10, 300, 1, department: 15),
            Account(20, 300, 2),
            Account(40, 300, 1, deleted: true),
            Account(50, 300, 3),
            Account(60, 399, 1),
            Account(70, 300, 1, company: 2),
        ]);
        var lines = Write("lines.json",
        [
            Line(9001, 10, item: 50, order: 700, task: 800, position: 7000, quantity: 10m, returned: 4m, entered: "2025-01-10T09:00:00",
                department: 15, branch: 3, lastDateTo: "2025-03-31T00:00:00"),
            Line(9002, 30, item: 50, order: 700, task: 899, quantity: 3m, journalIn: 2m, created: "2025-02-01T08:00:00"),
            Line(9003, 20, item: 51, order: 702, task: 820, quantity: 5m, returned: 5m, closed: true, dossierNumber: 250_000_999L,
                groupType: 2, warehouseRent: true, entered: "2025-01-20T10:00:00"),
            Line(9004, 40, item: 50, order: 700, task: 800, quantity: 2m),
            Line(9005, 10, item: 50, order: 700, task: 800, quantity: 1m, orderDeleted: true),
            Line(9006, 10, item: 50, order: 701, task: 800, quantity: 1m),
            Line(9007, 10, item: 59, order: 700, task: 800, quantity: 1m),
            Line(9008, 10, item: 50, order: 700, task: 800, quantity: 1m),
            Line(9009, 10, item: 50, order: 700, task: 800, quantity: 1m, deleted: true),
            Line(9010, 60, item: 50, order: 700, task: 800, quantity: 1m),
        ]);

        var saved = new Saved([], []);
        var flow = Flow(dryRun, existing ?? Empty(), existingLines ?? Existing((9008, null)), saved.Accounts, saved.Lines);
        await flow.RunAsync(accounts, lines, CancellationToken.None);
        return (flow, flow.Run.Report, saved);
    }

    private RentAccountImportFlow Flow(
        bool dryRun,
        RentExistingAccounts existing,
        IReadOnlyDictionary<int, RentImportExistingLine> existingLines,
        List<RentAccount> savedAccounts,
        List<RentAccountLine> savedLines)
    {
        var report = new OrderImportReport { Command = RentAccountImport.Command, DryRun = dryRun, LegacyCompanyId = 1 };
        return new RentAccountImportFlow
        {
            Run = new OrderImportRun(_tenant, dryRun, legacyCompanyId: 1, report),
            Customers = new Dictionary<int, Guid> { [300] = _customer300 },
            Items = new Dictionary<int, RentImportItem>
            {
                [50] = new RentImportItem(_item50, 1, false, false),
                [51] = new RentImportItem(_item51, null, false, false),
                [52] = new RentImportItem(_item52, 1, true, false),
            },
            Departments = new OrderDepartmentTargets(
                new Dictionary<int, Guid> { [15] = _department15 },
                new Dictionary<int, Guid> { [3] = _branch3 },
                new Dictionary<int, Guid>()),
            Existing = existing,
            LoadBlock = (rows, _) => Task.FromResult(Lookups(existingLines)),
            Persist = (accounts, lines, _) =>
            {
                savedAccounts.AddRange(accounts);
                savedLines.AddRange(lines);
                return Task.CompletedTask;
            },
            UpdateBilledThrough = (changes, _) =>
            {
                _updates.AddRange(changes);
                return Task.FromResult(changes.Count);
            },
            KeyDate = _keyDate,
        };
    }

    private static RentExistingAccounts Empty() => new(
        new Dictionary<int, RentAccountId>(),
        new HashSet<int>(),
        new Dictionary<(Guid, RentAccountKind), RentAccountId>());

    private static RentLineBlockLookups Lookups(IReadOnlyDictionary<int, RentImportExistingLine> existingLines) => new(
        new Dictionary<int, RentImportOrder>
        {
            [700] = new RentImportOrder(_order700, 1_000_700, new DateOnly(2025, 1, 5), _dossier500, _department15, _branch3, IsDeleted: false),
            [702] = new RentImportOrder(_order702, 1_000_702, new DateOnly(2025, 1, 6), Id(599), _department15, null, IsDeleted: false),
        },
        new Dictionary<int, RentImportTask>
        {
            [800] = new RentImportTask(_task800, _order700, 1, null, IsDeleted: false),
            [820] = new RentImportTask(_task820, _order702, 1, null, IsDeleted: false),
        },
        new Dictionary<Guid, RentImportTask>
        {
            [_order700] = new RentImportTask(_task801, _order700, 1, null, IsDeleted: false),
            [_order702] = new RentImportTask(_task820, _order702, 1, null, IsDeleted: false),
        },
        new Dictionary<int, OrderTarget> { [7000] = new OrderTarget(_position7000, false) },
        new Dictionary<Guid, long?> { [_dossier500] = 250_000_500L },
        existingLines);

    private static Dictionary<string, object?> Account(int id, int customer, int type, int department = 0, int company = 1, bool deleted = false) => new()
    {
        ["intRentAccountID"] = id,
        ["intCompanyID"] = company,
        ["intCustomerID"] = customer,
        ["intType"] = type,
        ["intCompDepID"] = department,
        ["dbStatus"] = deleted ? "D" : "A",
        ["dtmCreatedDate"] = "2024-12-01T10:00:00",
        ["strCreatedByName"] = "Muster",
    };

    private static Dictionary<string, object?> Line(
        int id,
        int account,
        int item,
        int order,
        int task,
        decimal quantity,
        decimal returned = 0m,
        int position = 0,
        string? entered = null,
        string created = "2025-01-01T07:00:00",
        bool closed = false,
        long? dossierNumber = null,
        int? groupType = null,
        bool warehouseRent = false,
        int department = 0,
        int branch = 0,
        string? lastDateTo = null,
        bool orderDeleted = false,
        bool deleted = false,
        decimal? journalIn = null,
        bool lastDateToFallback = false,
        int undatedPeriods = 0,
        string? lineFrom = null,
        decimal? lineFactor = null,
        string? unbookedTo = null,
        int otherCompanyPeriods = 0) => new()
    {
        ["intRentAccountDID"] = id,
        ["intCompanyID"] = 1,
        ["intRentAccountID"] = account,
        ["intItemID"] = item,
        ["intOrderID"] = order,
        ["intOrderTaskID"] = task,
        ["intOrderDID"] = position,
        ["decQty"] = quantity,
        ["decQtyReturned"] = returned,
        ["dtmDateEntered"] = entered,
        ["IsClosed"] = closed ? 1 : 0,
        ["intCompDepID"] = department,
        ["intCompDepBraID"] = branch,
        ["IsOrderDeleted"] = orderDeleted ? 1 : 0,
        ["intOrderNo"] = 1_000_000 + order,
        ["intrProjectNo"] = dossierNumber,
        ["intItemGroupType"] = groupType,
        ["IsWarehouseRent"] = warehouseRent ? 1 : 0,
        ["decQtyIn"] = journalIn ?? quantity,
        ["decQtyOut"] = returned,
        ["dtmLastDateTo"] = lastDateTo,
        ["IsLastDateToFallback"] = lastDateToFallback ? 1 : 0,
        ["intUndatedPeriodCount"] = undatedPeriods,
        ["dtmLastLineDateFrom"] = lineFrom,
        ["decLastLineFactor"] = lineFactor,
        ["dtmUnbookedLastDateTo"] = unbookedTo,
        ["intOtherCompanyPeriodCount"] = otherCompanyPeriods,
        ["dbStatus"] = deleted ? "D" : "A",
        ["dtmCreatedDate"] = created,
        ["strCreatedByName"] = "Muster",
    };

    private string Write(string fileName, List<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows));
        return path;
    }

    private static Guid Id(int value) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{value:D12}"));
}
#endif
