using System.Globalization;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Inventuren (Befehl <c>warehouse-inventories</c>; Entwurf Lager 7): <c>tblWarehouseInventory</c>
/// wird <c>inventory_runs</c>, <c>tblWarehouseInventoryDetail</c> <c>inventory_lines</c> und
/// <c>tblWarehouseInventoryJournal</c> <c>inventory_counts</c>; danach steht der Zähler <c>inventory-number</c>
/// auf der höchsten Nummer (Gesamtplan 3.3). Vorher: <c>identity</c>, <c>departments</c>, <c>items</c>,
/// <c>warehouse-locations</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Nummer des Laufs = alter Schlüssel; Status 0 → 1; Datum 1.1.1900 → Datum der Anlage.</item>
/// <item>Zählungen mit Ort über <c>intMappingID</c> (0 → ohne Ort); eine Seriennummer zählt je Lauf einmal (R-L41).</item>
/// <item>Gelöschte Läufe werden mit ihren Zeilen und Zählungen nicht übernommen.</item>
/// <item>Wiederholbar über die alten Schlüssel; der Zähler wird nie gesenkt.</item>
/// </list>
/// </remarks>
public static class WarehouseInventoryImport
{
    public const string Command = "warehouse-inventories";

    public const string RunFile = "tblWarehouseInventory.json";

    public const string LineFile = "tblWarehouseInventoryDetail.json";

    public const string CountFile = "tblWarehouseInventoryJournal.json";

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
        var runPath = OrderImportRunner.RequireFile(exportDirectory, RunFile);
        var linePath = OrderImportRunner.RequireFile(exportDirectory, LineFile);
        var countPath = OrderImportRunner.RequireFile(exportDirectory, CountFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblWarehouseInventory, tblWarehouseInventoryDetail, tblWarehouseInventoryJournal (Zähler inventory-number)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var flow = new WarehouseInventoryImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Items = await WarehouseImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            Users = await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken),
            Departments = (await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken)).Departments,
            Locations = await WarehouseImportLookups.LocationIndexAsync(warehouse, tenantId, cancellationToken),
            Existing = await WarehouseImportLookups.TrackedInventoryRunsAsync(warehouse, tenantId, cancellationToken),

            // Neue Läufe hinzufügen; neue Zeilen und Zählungen bestehender Läufe findet die Verfolgung selbst.
            Persist = async (runs, token) =>
            {
                warehouse.AddRange(runs);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
            },
            LoadHighest = token => WarehouseImportLookups.HighestInventoryNumberAsync(warehouse, tenantId, token),
            LoadCurrent = token => WarehouseImportLookups.InventoryCounterAsync(warehouse, tenantId, token),

            // Eine Anweisung, die nie senkt (Gesamtplan 3.3, G-W23; Muster rent-history-counter).
            Raise = (target, token) => warehouse.Database.ExecuteSqlRawAsync(
                RentHistoryCounterImport.UpsertSqlFor(warehouse),
                [tenantId, WarehouseCounterKeys.InventoryNumber, target],
                token),
        };

        await flow.RunAsync(runPath, linePath, countPath, cancellationToken);
        return report;
    }
}

/// <summary>
/// Ablauf von <c>warehouse-inventories</c> ohne Datenbank: bestehende Läufe, Nachschlagen, Speichern und der
/// Zähler kommen von aussen, damit Status, Datum, Zählungen, Zähler und Wiederholbarkeit ohne Datenbank prüfbar sind.
/// </summary>
internal sealed class WarehouseInventoryImportFlow
{
    public const string RunMissing = "Inventurlauf nicht übernommen; nicht übernommen";

    public const string SerialDuplicate = "Seriennummer in dieser Inventur schon gezählt (R-L41); nicht übernommen";

    public const string LineDuplicate = "Ort und Artikel doppelt in derselben Inventur; nicht übernommen (es gilt die Zeile mit dem kleinsten Schlüssel)";

    private const string RunColumn = LegacyInventoryRow.IdColumn;

    private const string LineColumn = LegacyInventoryDetailRow.IdColumn;

    private const string CountColumn = LegacyInventoryCountRow.IdColumn;

    private readonly Dictionary<int, InventoryRun> _targets = [];
    private readonly HashSet<int> _deletedRuns = [];

    public required OrderImportRun Run { get; init; }

    /// <summary><c>intItemID</c> → Id des Artikels.</summary>
    public required IReadOnlyDictionary<int, Guid> Items { get; init; }

    /// <summary><c>intUserID</c> → Id des Benutzers.</summary>
    public required IReadOnlyDictionary<int, Guid> Users { get; init; }

    /// <summary><c>intCompDepID</c> → Id des Bereichs.</summary>
    public required IReadOnlyDictionary<int, Guid> Departments { get; init; }

    public required WarehouseLocationIndex Locations { get; init; }

    /// <summary>Die Läufe des Mandanten vor dem Lauf (auch gelöschte) mit Zählungen und Zeilen, verfolgt.</summary>
    public required IReadOnlyList<InventoryRun> Existing { get; init; }

    /// <summary>Fügt die neuen Läufe hinzu und speichert alles (nicht im Probelauf).</summary>
    public required Func<IReadOnlyList<InventoryRun>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Höchste Nummer eines Laufs des Mandanten (auch gelöschter), sonst 0.</summary>
    public required Func<CancellationToken, Task<long>> LoadHighest { get; init; }

    /// <summary>Bisheriger Stand des Zählers, <c>null</c> = keiner.</summary>
    public required Func<CancellationToken, Task<long?>> LoadCurrent { get; init; }

    /// <summary>Hebt den Zähler auf den Stand (nie im Probelauf).</summary>
    public required Func<long, CancellationToken, Task<int>> Raise { get; init; }

    /// <summary>Die in diesem Lauf angelegten Läufe (auch im Probelauf).</summary>
    public List<InventoryRun> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string runPath, string linePath, string countPath, CancellationToken cancellationToken)
    {
        var runs = await ReadUniqueAsync(runPath, LegacyInventoryRow.Parse, RunColumn, cancellationToken);
        var lines = await ReadUniqueAsync(linePath, LegacyInventoryDetailRow.Parse, LineColumn, cancellationToken);
        var counts = await ReadUniqueAsync(countPath, LegacyInventoryCountRow.Parse, CountColumn, cancellationToken);
        Report.Count("tblWarehouseInventory: Quellzeilen", runs.Count);
        Report.Count("tblWarehouseInventoryDetail: Quellzeilen", lines.Count);
        Report.Count("tblWarehouseInventoryJournal: Quellzeilen", counts.Count);
        Report.SourceRows += runs.Count + lines.Count + counts.Count;

        var existingRuns = Existing.Where(run => run.LegacyId is not null).ToDictionary(run => run.LegacyId!.Value);
        var numbers = Existing.Select(run => run.Number).ToHashSet();
        var existingLines = Existing.SelectMany(run => run.Lines).Where(line => line.LegacyId is not null).Select(line => line.LegacyId!.Value).ToHashSet();
        var existingCounts = Existing.SelectMany(run => run.Counts).Where(count => count.LegacyId is not null).Select(count => count.LegacyId!.Value).ToHashSet();

        foreach (var row in runs.OrderBy(row => row.Id))
        {
            ImportRun(row, existingRuns, numbers);
        }

        foreach (var row in lines.OrderBy(row => row.Id))
        {
            ImportLine(row, existingLines);
        }

        foreach (var row in counts.OrderBy(row => row.Id))
        {
            ImportCount(row, existingCounts);
        }

        if (!Run.DryRun && Report.Imported > 0)
        {
            await Persist(Created, cancellationToken);
            Report.Batches++;
        }

        await RaiseCounterAsync(cancellationToken);
        Run.Finish();
    }

    private void ImportRun(LegacyInventoryRow row, Dictionary<int, InventoryRun> existingRuns, HashSet<int> numbers)
    {
        if (!Run.BelongsToCompany(row))
        {
            Report.OtherCompany++;
            return;
        }

        if (row.IsDeleted)
        {
            Report.SkippedDeleted++;
            Report.Count("Inventurlauf gelöscht; mit Zeilen und Zählungen nicht übernommen");
            _deletedRuns.Add(row.Id);
            return;
        }

        if (existingRuns.TryGetValue(row.Id, out var existing))
        {
            Report.Unchanged++;
            _targets[row.Id] = existing;
            return;
        }

        if (!numbers.Add(row.Id))
        {
            Report.Failed++;
            Run.Findings.Add("Nummer (= alter Schlüssel) im neuen System schon vergeben; nicht übernommen", RunColumn, row.Id);
            return;
        }

        if (WarehouseLegacyValues.RunStatus(row.Status) is not { } status)
        {
            status = InventoryStatus.Captured;
            Run.Findings.Add(string.Create(CultureInfo.InvariantCulture, $"Status {row.Status} unbekannt; als 1 übernommen"), RunColumn, row.Id);
        }
        else if (row.Status == 0)
        {
            Report.Count("Status 0 als 1 (erfasst) übernommen");
        }

        if (OrderLegacyValues.Date(row.Date) is null)
        {
            Report.Count("Datum leer (1.1.1900); Datum der Anlage übernommen");
        }

        var text = new OrderTextConverter(Run, RunColumn);
        var run = InventoryRun.Import(
            InventoryRunId.New(),
            row.Id,
            text.Line(row.Name, WarehouseValues.InventoryNameMaxLength, "Bezeichnung", row.Id, record: true),
            WarehouseLegacyValues.InventoryDate(row.Date, row.Stamp.CreatedAt, DateOnly.FromDateTime(Run.Now.UtcDateTime)),
            status,
            Run.Reference(Departments, row.DepartmentId, "intCompDepID", "Bereich", RunColumn, row.Id, record: true),
            Run.Reference(Users, row.UserId, "intUserID", "Benutzer", RunColumn, row.Id, record: true),
            row.Id);
        Run.Stamp(run, row.Stamp);
        Created.Add(run);
        _targets[row.Id] = run;
        Report.Imported++;
        Report.Count(string.Create(CultureInfo.InvariantCulture, $"Inventurläufe im Status {(int)status} übernommen"));
    }

    private void ImportLine(LegacyInventoryDetailRow row, HashSet<int> existingLines)
    {
        if (Target(row, row.RunId, LineColumn) is not { } run)
        {
            return;
        }

        if (existingLines.Contains(row.Id))
        {
            Report.Unchanged++;
            return;
        }

        if (Locations.ByMapping(row.MappingId) is not { } location)
        {
            Report.NotImported++;
            Run.Findings.Add("Inventurzeile ohne übernommenen Ort; nicht übernommen", LineColumn, row.Id);
            return;
        }

        if (!Items.TryGetValue(row.ItemId, out var itemId))
        {
            Report.Failed++;
            Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.NotTaken, row.ItemId, LineColumn, row.Id);
            return;
        }

        try
        {
            var line = run.ImportLine(
                location.Id,
                itemId,
                row.Quantity,
                row.Status == 3 ? 3 : 2,
                row.MoveType switch
                {
                    1 => StockMovementKind.Inbound,
                    2 => StockMovementKind.Outbound,
                    _ => null,
                },
                null,
                row.UpdatedQuantity,
                null,
                row.Id);
            Run.Stamp(line, row.Stamp);
            Report.Imported++;
        }
        catch (BusinessRuleViolationException exception)
        {
            // R-L42: je Inventur und (Ort, Artikel) eine Zeile; die erste (kleinster Schlüssel) gilt.
            Report.NotImported++;
            Run.Findings.Add(
                exception.Rule == WarehouseRuleNames.InventoryLineExists
                    ? LineDuplicate
                    : $"vom Lagerkern abgelehnt (Regel {exception.Rule}); nicht übernommen",
                LineColumn,
                row.Id);
        }
    }

    private void ImportCount(LegacyInventoryCountRow row, HashSet<int> existingCounts)
    {
        if (Target(row, row.RunId, CountColumn) is not { } run)
        {
            return;
        }

        if (existingCounts.Contains(row.Id))
        {
            Report.Unchanged++;
            return;
        }

        if (Math.Abs(row.Quantity) > WarehouseValues.MaxQuantity || !WarehouseValues.HasValidScale(row.Quantity))
        {
            Report.NotImported++;
            Run.Findings.Add("Menge ausserhalb der zulässigen Menge; nicht übernommen", CountColumn, row.Id);
            return;
        }

        var location = Locations.ByMapping(row.MappingId);
        if (location is null && row.MappingId > 0)
        {
            Run.Findings.Missing("intMappingID", "Ort", OrderImportRun.TakenWithout, row.MappingId, CountColumn, row.Id);
        }

        var itemId = Run.Reference(Items, row.ItemId, "intItemID", "Artikel", CountColumn, row.Id, record: true);
        if (WarehouseLegacyValues.CountStatus(row.Status) is not { } status)
        {
            status = 1;
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"Zählungen im Status {row.Status} als 1 (erfasst) übernommen"));
        }

        if (row.DetailId > 0)
        {
            Report.Count("Verweis der Zählung auf die Inventurzeile (intWarehouseInventoryDID) nicht übernommen");
        }

        try
        {
            var count = run.AddCount(
                location?.Id,
                itemId,
                row.Quantity,
                row.SerialNumber ?? string.Empty,
                Run.Reference(Users, row.UserId, "intUserID", "Benutzer", CountColumn, row.Id, record: true),
                InventoryCountOrigin.Migration,
                row.Stamp.CreatedAt is { } created ? OrderImportRun.ToOffset(created) : Run.Now,
                row.Id,
                row.UserName ?? (row.UserId > 0 ? LegacyJson.LegacyUserPrefix + row.UserId.ToString(CultureInfo.InvariantCulture) : string.Empty),
                status);
            Run.Stamp(count, row.Stamp);
            Report.Imported++;
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"Zählungen im Status {status} übernommen"));
        }
        catch (BusinessRuleViolationException)
        {
            Report.NotImported++;
            Run.Findings.Add(SerialDuplicate, CountColumn, row.Id);
        }
    }

    /// <summary>Der Lauf einer Zeile oder Zählung; <c>null</c>, wenn die Zeile nicht übernommen wird (gezählt).</summary>
    private InventoryRun? Target(IOrderLegacyRow row, int runId, string column)
    {
        if (!Run.BelongsToCompany(row))
        {
            Report.OtherCompany++;
            return null;
        }

        if (row.IsDeleted || _deletedRuns.Contains(runId))
        {
            Report.SkippedDeleted++;
            return null;
        }

        if (_targets.TryGetValue(runId, out var run))
        {
            return run;
        }

        Report.NotImported++;
        Run.Findings.Add(RunMissing, column, row.Id);
        return null;
    }

    /// <summary>Hebt <c>inventory-number</c> auf die höchste Nummer (Entwurf Lager 7; nie gesenkt).</summary>
    private async Task RaiseCounterAsync(CancellationToken cancellationToken)
    {
        var highest = Math.Max(await LoadHighest(cancellationToken), Created.Count == 0 ? 0L : Created.Max(run => (long)run.Number));
        var current = await LoadCurrent(cancellationToken);
        var target = WarehouseLegacyValues.CounterValue(highest, current ?? 0L);
        var raise = target > (current ?? 0L);
        if (!Run.DryRun && raise)
        {
            await Raise(target, cancellationToken);
        }

        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Zähler {WarehouseCounterKeys.InventoryNumber}: höchste Nummer {highest}, bisheriger Stand {(current is { } before ? before.ToString(CultureInfo.InvariantCulture) : "keiner")}; " +
            $"{(raise ? $"neuer Stand {target}" : "unverändert")} (nächste Inventur {target + 1})."));
    }

    private static async Task<List<TRow>> ReadUniqueAsync<TRow>(
        string path,
        Func<System.Text.Json.JsonElement, TRow> parse,
        string column,
        CancellationToken cancellationToken)
        where TRow : IOrderLegacyRow
    {
        var rows = await OrderRowReader.ReadAllAsync(path, parse, cancellationToken);
        var duplicates = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        return duplicates.Count == 0
            ? rows
            : throw new InvalidDataException($"Der Export '{Path.GetFileName(path)}' enthält {column} mehrfach: {OrderFindings.JoinIds(duplicates)}.");
    }
}
