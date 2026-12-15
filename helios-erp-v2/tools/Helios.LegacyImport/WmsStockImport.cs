using System.Text.Json;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt Bestände und Lagerjournal des WMS (Befehl <c>wms-stock</c>; Entwurf 7.3): <c>tblWarehouseDetail</c> mit
/// Zuordnung Typ 7 wird <c>stock_balances</c> am Fach (Eltern-Mapping, Zuordnung «stock»), <c>tblWarehouseJournal</c>
/// (alle Jahre) wird <c>stock_movements</c> mit Herkunft 9 (Zuordnung «movement»). Vorher: <c>wms-items</c>,
/// <c>wms-locations</c>, <c>wms-clients</c> (Benutzer). Die Fächer des Journals (Stammschlüssel je Ebene) werden über
/// <c>WMS_tblWarehouseMapping.json</c> (Export von <c>wms-locations</c>) ihrer Zuordnung zugeordnet.
/// </summary>
public static class WmsStockImport
{
    public const string Command = "wms-stock";

    public const string DetailFile = "WMS_tblWarehouseDetail.json";

    public const string JournalFile = "WMS_tblWarehouseJournal.json";

    public const int BlockSize = 1_000;

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var detailPath = OrderImportRunner.RequireFile(exportDirectory, DetailFile);
        var journalPath = OrderImportRunner.RequireFile(exportDirectory, JournalFile);
        var mappingPath = OrderImportRunner.RequireFile(exportDirectory, WmsLocationImport.MappingFile);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblWarehouseDetail, tblWarehouseJournal (Orte über tblWarehouseMapping) des WMS",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var stockKeys = new WmsKeyBook(WmsLegacyEntities.Stock, await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Stock, cancellationToken));
        var movementKeys = new WmsKeyBook(WmsLegacyEntities.Movement, await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Movement, cancellationToken));
        var locationKeys = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Location, cancellationToken);

        // Vorhandene Bestände an den Orten des WMS (verfolgt): am Stichtag an das Altsystem angeglichen.
        var balances = await WmsImportLookups.TrackedBalancesAsync(warehouse, tenantId, locationKeys.Values, cancellationToken);
        var flow = new WmsStockImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Items = await WmsItemKeysAsync(warehouse, tenantId, cancellationToken),
            LocationKeys = locationKeys,
            Balances = balances.ToDictionary(balance => (balance.LocationId, balance.ItemId)),
            UserKeys = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.User, cancellationToken),
            Locations = await WarehouseImportLookups.LocationIndexAsync(warehouse, tenantId, cancellationToken),
            StockKeys = stockKeys,
            MovementKeys = movementKeys,
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await WmsImportLookups.StageKeysAsync(warehouse, tenantId, stockKeys, token);
                await WmsImportLookups.StageKeysAsync(warehouse, tenantId, movementKeys, token);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
                stockKeys.Saved();
                movementKeys.Saved();
            },
        };

        await flow.RunAsync(detailPath, journalPath, mappingPath, cancellationToken);
        return report;
    }

    /// <summary>Artikel des WMS: Kundenartikel (<c>wms_items.LegacyId</c>), sonst die Zuordnung «erp-item».</summary>
    internal static async Task<Dictionary<int, Guid>> WmsItemKeysAsync(WarehouseDbContext warehouse, Guid tenantId, CancellationToken cancellationToken)
    {
        var map = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.ErpItem, cancellationToken);
        var items = WmsImportLookups.Limit(
            await warehouse.Set<WmsItem>().IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.TenantId == tenantId && item.LegacyId != null)
                .Take(WmsImportLookups.MaxMasterRows + 1)
                .Select(item => new { LegacyId = item.LegacyId!.Value, item.Id })
                .ToListAsync(cancellationToken),
            WmsImportLookups.MaxMasterRows,
            "Kundenartikel");
        foreach (var item in items)
        {
            map[item.LegacyId] = item.Id.Value;
        }

        return map;
    }
}

/// <summary>Eine Zeile von <c>tblWarehouseDetail</c> oder <c>tblWarehouseJournal</c> mit ihrer Herkunft.</summary>
internal sealed record WmsSourced<TRow>(string SourceDb, TRow Row);

/// <summary>Ablauf von <c>wms-stock</c> ohne Datenbank.</summary>
internal sealed class WmsStockImportFlow
{
    public const string WithoutBin = "Bestandszeile ohne Fach (Zuordnung Typ 7 fehlt oder Fach nicht übernommen); nicht übernommen";

    public const string NegativeQuantity = "Menge nicht positiv (negative Bestände seit 17.11.2016 möglich, wie LE 7); nicht übernommen";

    public const string ItemMissing = "Artikel weder Kundenartikel noch zugeordneter Helios-Artikel; nicht übernommen";

    public const string LocationUnresolved = "Ort des Journals (Stammschlüssel je Ebene) nicht übernommen; Seite leer übernommen";

    public const string UnknownMove = "Bewegungsart unbekannt oder ohne Ort; nicht übernommen";

    public const string UserMissing = "WMS-Benutzer ohne Helios-Benutzer; nur der Name übernommen";

    public const string MultipleMappings = "Bestandszeile mit mehreren Zuordnungen (Typ 7, im Export mehrfach); es gilt die nicht gelöschte mit dem kleinsten Schlüssel der Zuordnung";

    public const string BalanceChanged = "Bestand in Helios seit der Übernahme geändert; nicht an das Altsystem angeglichen (von Hand prüfen)";

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, Guid> Items { get; init; }

    public required IReadOnlyDictionary<int, Guid> LocationKeys { get; init; }

    public required IReadOnlyDictionary<int, Guid> UserKeys { get; init; }

    public required WarehouseLocationIndex Locations { get; init; }

    /// <summary>Vorhandene Bestände an den Orten des WMS (verfolgt), nach Ort und Artikel.</summary>
    public required Dictionary<(StorageLocationId LocationId, Guid ItemId), StockBalance> Balances { get; init; }

    public required WmsKeyBook StockKeys { get; init; }

    public required WmsKeyBook MovementKeys { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Ohne Angaben des Altsystems: «unberührt» heisst dann nur «von keinem Benutzer geändert».</summary>
    private static readonly LegacyStamp Unstamped = new(null, string.Empty, null, string.Empty);

    public List<StockBalance> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string detailPath, string journalPath, string mappingPath, CancellationToken cancellationToken)
    {
        var details = await ReadAsync(detailPath, LegacyWarehouseDetailRow.Parse, allowEmpty: false, cancellationToken);
        var journal = await ReadAsync(journalPath, LegacyWarehouseJournalRow.Parse, allowEmpty: true, cancellationToken);
        var mappings = await WmsImportSource.ReadAllAsync(mappingPath, WmsMappingRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var byElement = mappings
            .OrderBy(row => row.IsDeleted)
            .ThenBy(row => row.Id)
            .GroupBy(row => (row.Type, row.ElementId))
            .ToDictionary(group => group.Key, group => group.First().Id);

        var added = new List<object>();
        ImportBalances(details, added);
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }

        added.Clear();
        var lineNumbers = journal
            .Where(row => row.QueueId > 0)
            .GroupBy(row => row.QueueId)
            .SelectMany(group => group.OrderBy(row => row.Id).Select((row, index) => (row.Id, Line: index + 1)))
            .ToDictionary(entry => entry.Id, entry => entry.Line);
        foreach (var block in journal.OrderBy(row => row.Id).Chunk(WmsStockImport.BlockSize))
        {
            foreach (var row in block)
            {
                ImportMovement(row, byElement, lineNumbers, added);
            }

            Report.Batches++;
            if (!Run.DryRun && added.Count > 0)
            {
                await Persist(added, cancellationToken);
            }

            added.Clear();
        }

        Run.Finish();
    }

    private static async Task<List<TRow>> ReadAsync<TRow>(string path, Func<JsonElement, TRow> parse, bool allowEmpty, CancellationToken cancellationToken)
    {
        await WmsImportSource.RequireAsync(path, WmsImportSource.WmsDatabase, allowEmpty, cancellationToken);
        var rows = await OrderRowReader.ReadAllAsync(path, row => new WmsSourced<TRow>(WmsLegacyRow.Source(row), parse(row)), cancellationToken);
        if (rows.FirstOrDefault(row => row.SourceDb != WmsImportSource.WmsDatabase) is not null)
        {
            throw new InvalidDataException(WmsImportSource.WrongSource(path, WmsImportSource.WmsDatabase));
        }

        return [.. rows.Select(row => row.Row)];
    }

    private void ImportBalances(List<LegacyWarehouseDetailRow> exported, List<object> added)
    {
        Report.Count("tblWarehouseDetail: Exportzeilen (mit Zuordnung Typ 7)", exported.Count);
        var rows = WmsLegacyValues.OneMappingPerDetail(
            exported,
            row => row.Id,
            row => row.MappingId,
            row => row.IsMappingDeleted,
            (chosen, _) => Run.Findings.Add(MultipleMappings, LegacyWarehouseDetailRow.IdColumn, chosen.Id));
        var groups = new Dictionary<(StorageLocationId Location, Guid Item), List<LegacyWarehouseDetailRow>>();
        foreach (var row in rows)
        {
            Report.SourceRows++;
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            if (row.IsDeleted || row.IsMappingDeleted)
            {
                Report.SkippedDeleted++;
                continue;
            }

            if (row.Quantity <= 0)
            {
                Run.Findings.Add(NegativeQuantity, LegacyWarehouseDetailRow.IdColumn, row.Id);
                Report.NotImported++;
                continue;
            }

            if (row.MappingId is null || !LocationKeys.TryGetValue(row.ParentMappingId, out var location))
            {
                Run.Findings.Add(WithoutBin, LegacyWarehouseDetailRow.IdColumn, row.Id);
                Report.NotImported++;
                continue;
            }

            if (!Items.TryGetValue(row.ItemId, out var item))
            {
                Run.Findings.Add(ItemMissing, LegacyWarehouseDetailRow.IdColumn, row.Id);
                Report.NotImported++;
                continue;
            }

            var key = (new StorageLocationId(location), item);
            if (!groups.TryGetValue(key, out var list))
            {
                list = [];
                groups[key] = list;
            }

            list.Add(row);
        }

        foreach (var (key, list) in groups)
        {
            var quantity = list.Sum(row => row.Quantity);
            if (Balances.TryGetValue(key, out var existing))
            {
                Reconcile(existing, quantity, list[0].Id);
                list.ForEach(row => StockKeys.Set(row.Id, existing.Id.Value));
                continue;
            }

            var first = list.OrderBy(row => row.Stamp.CreatedAt ?? DateTime.MaxValue).ThenBy(row => row.Id).First();
            try
            {
                var balance = StockBalance.Open(StockBalanceId.New(), key.Location, key.Item, quantity, first.Stamp.CreatedAt is { } at ? OrderImportRun.ToOffset(at) : Run.Now);
                Run.Stamp(balance, first.Stamp);
                Balances[key] = balance;
                list.ForEach(row => StockKeys.Set(row.Id, balance.Id.Value));
                Created.Add(balance);
                added.Add(balance);
                Report.Imported += list.Count;
                if (list.Count > 1)
                {
                    Report.Count("Bestandszeilen summiert (mehrere je Fach und Artikel)");
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", LegacyWarehouseDetailRow.IdColumn, list[0].Id);
                Report.Failed += list.Count;
            }
        }

        // Am Stichtag: Bestände an Orten des WMS, die das Altsystem nicht mehr kennt, gehen auf 0.
        foreach (var (key, balance) in Balances.Where(entry => !groups.ContainsKey(entry.Key) && entry.Value.Quantity > 0m))
        {
            Reconcile(balance, 0m, null);
        }
    }

    /// <summary>
    /// Gleicht einen vorhandenen Bestand an die Summe des Altsystems an (Stichtag, Entwurf 7.4), nur wenn ihn seit der
    /// Übernahme niemand in Helios geändert hat.
    /// </summary>
    private void Reconcile(StockBalance balance, decimal quantity, int? detailId)
    {
        var difference = quantity - balance.Quantity;
        if (difference == 0m)
        {
            Report.Unchanged++;
            return;
        }

        if (!OrderImportRun.IsUntouchedSinceImport(balance, Unstamped))
        {
            if (detailId is { } id)
            {
                Run.Findings.Add(BalanceChanged, LegacyWarehouseDetailRow.IdColumn, id);
            }
            else
            {
                Report.Count(BalanceChanged + " (ohne Bestandszeile im Altsystem)");
            }

            Report.NotUpdatedChanged++;
            return;
        }

        try
        {
            if (difference > 0m)
            {
                balance.Add(difference);
            }
            else
            {
                balance.Remove(-difference);
            }

            Report.Updated++;
            Report.Count(detailId is null
                ? "Bestände ohne Bestandszeile im Altsystem auf 0 gesetzt (Stichtag)"
                : "Bestände an das Altsystem angeglichen (Stichtag)");
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); Bestand nicht angeglichen", LegacyWarehouseDetailRow.IdColumn, detailId ?? 0);
            Report.Failed++;
        }
    }

    private void ImportMovement(
        LegacyWarehouseJournalRow row,
        Dictionary<(int Type, int ElementId), int> byElement,
        Dictionary<int, int> lineNumbers,
        List<object> added)
    {
        Report.Count("Lagerjournal: Zeilen im Export");
        if (!Run.BelongsToCompany(row) || row.IsDeleted)
        {
            Report.Count("Lagerjournal: andere Firma oder gelöscht");
            return;
        }

        if (MovementKeys.TryGet(row.Id, out _))
        {
            Report.Count("Lagerjournal: schon übernommen");
            return;
        }

        if (row.QueueId <= 0)
        {
            Report.Count("Lagerjournal: Zeilen ohne Scanner-Vorgang (intQueueID 0 oder leer)");
        }

        var from = Side(row.WarehouseFrom, row.FloorFrom, row.RackFrom, row.BinFrom);
        var to = Side(row.WarehouseTo, row.FloorTo, row.RackTo, row.BinTo);
        if (WmsLegacyValues.JournalMovement(row.MoveType, from is not null, to is not null, row.Text) is not { } movement)
        {
            Run.Findings.Add(UnknownMove, LegacyWarehouseJournalRow.IdColumn, row.Id);
            Report.Count("Lagerjournal: nicht übernommen");
            return;
        }

        if (movement.Kind != WarehouseLegacyValues.MovementKind(row.MoveType))
        {
            Report.Count("Lagerjournal: Umlagerung mit nur einer Seite als Ausgang bzw. Eingang (A-WK-05)");
        }

        if (!Items.TryGetValue(row.ItemId, out var item))
        {
            Run.Findings.Add(ItemMissing, LegacyWarehouseJournalRow.IdColumn, row.Id);
            Report.Count("Lagerjournal: nicht übernommen");
            return;
        }

        var fromId = movement.Kind == StockMovementKind.Inbound ? null : Resolve(from, byElement, row.Id);
        var toId = movement.Kind == StockMovementKind.Outbound ? null : Resolve(to, byElement, row.Id);
        var bookedAt = RentLegacyValues.MovedAt(row.MoveDate, row.MoveTime, row.Stamp.CreatedAt, Run.Now);
        Guid? userId = row.UserId > 0 && UserKeys.TryGetValue(row.UserId, out var user) ? user : null;
        if (row.UserId > 0 && userId is null)
        {
            Run.Findings.Add(UserMissing, LegacyWarehouseJournalRow.IdColumn, row.Id);
        }

        var draft = new StockMovementDraft(
            WmsImportIds.QueueBooking(Run.TenantId, row.QueueId, row.Id),
            row.QueueId > 0 ? lineNumbers[row.Id] : 1,
            movement.Kind,
            item,
            WarehouseLegacyValues.Measure(row.Quantity),
            fromId,
            fromId is { } source ? Locations.PathOf(source) : string.Empty,
            toId,
            toId is { } target ? Locations.PathOf(target) : string.Empty,
            WarehouseLegacyValues.ValueDate(row.MoveDate, row.Stamp.CreatedAt) ?? DateOnly.FromDateTime(bookedAt.UtcDateTime),
            userId,
            null,
            null,
            null,
            null,
            false,
            StockMovementOrigin.Migration,
            null,
            movement.Text.Length > 0 ? movement.Text : row.Text?.Trim() ?? string.Empty,
            false);
        try
        {
            var stored = StockMovement.Record(StockMovementId.New(), draft, bookedAt, legacyId: null, bookedByName: OrderImportRun.LimitUser(row.UserName ?? string.Empty));
            Run.Stamp(stored, row.Stamp);
            MovementKeys.Set(row.Id, stored.Id.Value);
            added.Add(stored);
            Report.Count("Lagerjournal: übernommen");
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", LegacyWarehouseJournalRow.IdColumn, row.Id);
            Report.Failed++;
        }
    }

    /// <summary>Die tiefste belegte Ebene einer Seite (Fach vor Gestell vor Stockwerk vor Lagerhaus).</summary>
    private static (int Type, int ElementId)? Side(int warehouse, int floor, int rack, int bin) =>
        bin > 0 ? (4, bin) : rack > 0 ? (3, rack) : floor > 0 ? (2, floor) : warehouse > 0 ? (1, warehouse) : null;

    private StorageLocationId? Resolve((int Type, int ElementId)? side, Dictionary<(int Type, int ElementId), int> byElement, int rowId)
    {
        if (side is not { } value)
        {
            return null;
        }

        if (byElement.TryGetValue(value, out var mapping) && LocationKeys.TryGetValue(mapping, out var location))
        {
            return new StorageLocationId(location);
        }

        Run.Findings.Add(LocationUnresolved, LegacyWarehouseJournalRow.IdColumn, rowId);
        return null;
    }
}
