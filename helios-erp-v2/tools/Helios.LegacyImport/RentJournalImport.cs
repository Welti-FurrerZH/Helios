using System.Globalization;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt das Journal des Mietkontos (Befehl <c>rent-journal</c>; Entwurf Mietkonto 7.2 bis 7.4).
/// Nach <c>rent-accounts</c>. Liest den Export (rund 1.6 Mio. Zeilen) als Strom und speichert in Blöcken
/// von 5'000 Zeilen; die Zeilen einer Position bleiben im selben Block.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Journalzeilen werden nur ergänzt: eine bereits übernommene Zeile (alter Schlüssel) bleibt.</item>
/// <item>
/// Zweiter Durchgang für geschlossene Positionen: Mit einer Zeile «Verkauf» bzw. «automatische
/// Rücknahme» erhält eine Position mit Grund «Altdaten» diesen Grund (<see cref="RentAccountLine.ImportLegacyEntry"/>).
/// </item>
/// <item>Mengen der Position bleiben wie übernommen; Abweichungen zählt <c>rent-accounts</c>.</item>
/// </list>
/// </remarks>
public static class RentJournalImport
{
    public const string Command = "rent-journal";

    public const string JournalFile = "tblCustRentAccountJournal.json";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var path = OrderImportRunner.RequireFile(exportDirectory, JournalFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblCustRentAccountJournal",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var orders = services.GetRequiredService<OrderDbContext>();
        var flow = new RentJournalImportFlow
        {
            Run = run,
            Items = await RentImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            LoadLines = (ids, token) => RentImportLookups.LinesWithEntriesAsync(warehouse, tenantId, ids, token),
            LoadPositions = (rows, token) => RentImportLookups.JournalPositionsAsync(orders, tenantId, rows, token),
            Save = async token => await warehouse.SaveChangesAsync(token),
            Clear = () => warehouse.ChangeTracker.Clear(),
        };

        await flow.RunAsync(path, cancellationToken);
        return report;
    }
}

/// <summary>
/// Ablauf von <c>rent-journal</c> ohne Datenbank: Laden, Speichern und Leeren kommen von aussen, damit sich
/// Zuordnung, Zählung und Wiederholbarkeit ohne Datenbank prüfen lassen.
/// </summary>
internal sealed class RentJournalImportFlow
{
    public const int BlockSize = 5000;

    public const string Table = "tblCustRentAccountJournal";

    public const string LineNotImported = "Position nicht übernommen oder im neuen System gelöscht";

    public const string RowDeleted = "Journalzeile im Altsystem gelöscht";

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, RentImportItem> Items { get; init; }

    /// <summary>Lädt Positionen nach altem Schlüssel, verfolgt und mit ihrem Journal.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<Dictionary<int, RentAccountLine>>> LoadLines { get; init; }

    /// <summary>Lädt die Auftragspositionen eines Blocks nach altem Schlüssel.</summary>
    public required Func<IReadOnlyList<LegacyRentJournalRow>, CancellationToken, Task<Dictionary<int, OrderTarget>>> LoadPositions { get; init; }

    /// <summary>Speichert den Block (nicht im Probelauf).</summary>
    public required Func<CancellationToken, Task> Save { get; init; }

    /// <summary>Leert die Verfolgung nach jedem Block (auch im Probelauf).</summary>
    public required Action Clear { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string path, CancellationToken cancellationToken)
    {
        // Erster Durchgang: Format, doppelte Schlüssel und Sortierung nach Position, bevor etwas gespeichert wird.
        var scan = await OrderRowReader.ScanAsync(
            path,
            LegacyRentJournalRow.Parse,
            LegacyRentJournalRow.IdColumn,
            Run.BelongsToCompany,
            row => row.LineId,
            null,
            cancellationToken);
        Report.SourceRows += scan.Rows;
        Report.Count(Table + ": Quellzeilen", scan.Rows);

        await foreach (var block in OrderRowReader.ReadBlocksAsync(path, LegacyRentJournalRow.Parse, BlockSize, row => row.LineId, cancellationToken))
        {
            var rows = new List<LegacyRentJournalRow>(block.Count);
            foreach (var row in block)
            {
                if (!Run.BelongsToCompany(row))
                {
                    Report.OtherCompany++;
                }
                else if (row.IsDeleted)
                {
                    Report.SkippedDeleted++;
                    Report.Count("nicht übernommen: " + RowDeleted);
                }
                else
                {
                    rows.Add(row);
                }
            }

            if (rows.Count > 0)
            {
                await ProcessBlockAsync(rows, cancellationToken);
            }
        }

        Run.Finish();
    }

    private async Task ProcessBlockAsync(List<LegacyRentJournalRow> rows, CancellationToken cancellationToken)
    {
        var lines = await LoadLines(RentImportLookups.Keys(rows.Select(row => row.LineId)), cancellationToken);
        var positions = await LoadPositions(rows, cancellationToken);
        var reasons = lines.Values.ToDictionary(line => line.Id, line => line.ClosedReason);
        var added = 0;
        foreach (var row in rows)
        {
            if (!lines.TryGetValue(row.LineId, out var line) || line.IsDeleted)
            {
                Report.NotImported++;
                Report.Count("nicht übernommen: " + LineNotImported);
                Run.Findings.Missing("intRentAccountDID", "Position", "nicht übernommen", row.LineId, LegacyRentJournalRow.IdColumn, row.Id);
                continue;
            }

            if (line.Entries.Any(entry => entry.LegacyId == row.Id))
            {
                Report.Unchanged++;
                continue;
            }

            var entry = Import(line, row, positions);
            Run.Stamp(entry, row.Stamp);
            Report.Imported++;
            added++;
        }

        foreach (var line in lines.Values)
        {
            if (reasons.TryGetValue(line.Id, out var before) && before != line.ClosedReason)
            {
                Report.Count(string.Create(CultureInfo.InvariantCulture, $"Grund «geschlossen» aus dem Journal: {line.ClosedReason}"));
            }
        }

        if (!Run.DryRun && added > 0)
        {
            await Save(cancellationToken);
            Report.Batches++;
        }

        Clear();
    }

    private RentJournalEntry Import(RentAccountLine line, LegacyRentJournalRow row, Dictionary<int, OrderTarget> positions)
    {
        if (row.MoveType is not (1 or 2))
        {
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"Bewegungsart {row.MoveType} als Rücknahme übernommen"));
        }

        var kind = RentLegacyEntryKinds.FromLegacy(row.MoveType, row.Text);
        Report.Count("Journalzeilen Art " + kind);
        var movedAt = RentLegacyValues.MovedAt(row.MoveDate, row.MoveTime, row.Stamp.CreatedAt, Run.Now);
        if (OrderLegacyValues.Date(row.ValueDate) is null)
        {
            Report.Count("Valuta leer; Datum der Bewegung übernommen");
        }

        var itemId = Guid.Empty;
        if (row.ItemId > 0 && Items.TryGetValue(row.ItemId, out var item))
        {
            itemId = item.Id;
        }
        else
        {
            Report.Count("Artikel der Journalzeile unbekannt; Artikel der Position übernommen");
        }

        Guid? positionId = null;
        if (row.PositionId > 0)
        {
            if (positions.TryGetValue(row.PositionId, out var position) && !position.IsDeleted)
            {
                positionId = position.Id;
            }
            else
            {
                Report.Count("Auftragsposition der Journalzeile fehlt oder gelöscht; ohne übernommen");
            }
        }

        var recorded = RentLegacyEntryKinds.IsRecordedInHistory(row.InvoicePeriodId, row.Text);
        if (!recorded)
        {
            Report.Count("Verkauf noch nicht im Mietverlauf (erfasst der nächste Lauf)");
        }

        var before = line.EntryCount;
        line.ImportLegacyEntry(new RentJournalEntryLegacyData
        {
            LegacyId = row.Id,
            MoveType = RentLegacyEntryKinds.MoveTypeFromLegacy(row.MoveType),
            Kind = kind,
            Quantity = row.Quantity,
            ItemId = itemId,
            PositionId = positionId,
            Text = row.Text,
            ValueDate = RentLegacyValues.ValueDate(row.ValueDate, movedAt),
            MovedAt = movedAt,
            IsRecordedInHistory = recorded,
        });

        return line.EntryCount > before
            ? line.Entries[^1]
            : throw new InvalidOperationException($"Die Journalzeile {row.Id} wurde nicht angefügt.");
    }
}
