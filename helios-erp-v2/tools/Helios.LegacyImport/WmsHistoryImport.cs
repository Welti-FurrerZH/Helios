using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Läufe der Lagerhistorie (Befehl <c>wms-history [--with-lines]</c>; Entwurf 7.1, 7.3, WR-82):
/// <c>Pallets</c> = <c>decTotalPalette</c>, <c>TotalQuantity</c> = <c>decTotalQty</c> unverändert, <c>LocationCount</c>
/// aus dem Export. Detailzeilen (2,5 Mio.) nur mit <c>--with-lines</c> (Q-WK-1), gestreamt je Lauf; ein schon ohne
/// Zeilen übernommener Lauf wird dabei nachgefüllt. Das Fach einer Zeile ist die übergeordnete Zuordnung ihrer
/// Bestandszeile (Art 7; <c>usp_WMS_WARE_SaveInventoryHistory</c>). Vorher: <c>wms-clients</c>, <c>wms-items</c>,
/// <c>wms-locations</c>.
/// </summary>
public static class WmsHistoryImport
{
    public const string Command = "wms-history";

    public const string RunFile = "WMS_xst_trtWMSStockHistoryQueue.json";

    public const string LineFile = "WMS_xst_trtWMSStockHistoryDetail.json";

    public const int BlockSize = 2_000;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, WmsImportOptions.Parse(arguments), cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        WmsImportOptions options,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var runPath = OrderImportRunner.RequireFile(exportDirectory, RunFile);
        var linePath = options.WithLines ? OrderImportRunner.RequireFile(exportDirectory, LineFile) : null;
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "xst_trtWMSStockHistoryQueue/Total des WMS" + (options.WithLines ? ", xst_trtWMSStockHistoryDetail" : string.Empty),
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();

        // Index (tenant_id, client_id, run_date); 11'268 Läufe.
        var existing = await warehouse.Set<WmsStockHistoryRun>().IgnoreQueryFilters().AsNoTracking()
            .Where(run => run.TenantId == tenantId).Take(WmsImportLookups.MaxKeys).Select(run => new { run.ClientId, run.RunDate }).ToListAsync(cancellationToken);
        // Mit --with-lines: übernommene Läufe ohne Detailzeilen (verfolgt) werden nachgefüllt; Fremdschlüssel run_id.
        var withoutLines = options.WithLines
            ? await warehouse.Set<WmsStockHistoryRun>().IgnoreQueryFilters()
                .Where(run => run.TenantId == tenantId && run.LegacyId != null && !run.Lines.Any())
                .OrderBy(run => run.LegacyId).Take(WmsImportLookups.MaxKeys).ToListAsync(cancellationToken)
            : [];
        var flow = new WmsHistoryImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = await warehouse.Set<WmsClient>().IgnoreQueryFilters().AsNoTracking().Where(client => client.TenantId == tenantId && client.LegacyId != null)
                .Take(WmsImportLookups.MaxMasterRows).ToDictionaryAsync(client => client.LegacyId!.Value, client => client.Id, cancellationToken),
            Items = options.WithLines ? await WmsStockImport.WmsItemKeysAsync(warehouse, tenantId, cancellationToken) : new Dictionary<int, Guid>(),
            LocationKeys = options.WithLines ? await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Location, cancellationToken) : new Dictionary<int, Guid>(),
            ExistingRuns = [.. existing.Select(run => (run.ClientId, run.RunDate))],
            RunsWithoutLines = withoutLines.ToDictionary(run => (run.ClientId, run.RunDate)),
            Persist = async (batch, token) =>
            {
                // Neue Läufe hinzufügen; nachgefüllte sind verfolgt (ihre neuen Zeilen erkennt SaveChanges).
                foreach (var entity in batch.Where(entity => warehouse.Entry(entity).State == EntityState.Detached))
                {
                    warehouse.Add(entity);
                }

                await warehouse.SaveChangesAsync(token);

                // Nur die gespeicherten Läufe lösen; die noch nachzufüllenden bleiben verfolgt.
                foreach (var run in batch.OfType<WmsStockHistoryRun>())
                {
                    foreach (var line in run.Lines)
                    {
                        warehouse.Entry(line).State = EntityState.Detached;
                    }

                    warehouse.Entry(run).State = EntityState.Detached;
                }
            },
        };

        await flow.RunAsync(runPath, linePath, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-history</c> ohne Datenbank.</summary>
internal sealed class WmsHistoryImportFlow
{
    public const string ClientMissing = "Lagerkunde nicht übernommen; Lauf nicht übernommen";

    public const string SecondRun = "zweiter Lauf desselben Tags und Lagerkunden; der spätere gilt (WR-80), dieser nicht übernommen";

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, WmsClientId> Clients { get; init; }

    public required IReadOnlyDictionary<int, Guid> Items { get; init; }

    public required IReadOnlyDictionary<int, Guid> LocationKeys { get; init; }

    /// <summary>Vorhandene Läufe (Lagerkunde, Tag): bleiben, wie sie sind (ausser dem Nachfüllen der Zeilen).</summary>
    public required HashSet<(WmsClientId ClientId, DateOnly RunDate)> ExistingRuns { get; init; }

    /// <summary>Übernommene Läufe ohne Detailzeilen (verfolgt); mit <c>--with-lines</c> nachgefüllt.</summary>
    public IReadOnlyDictionary<(WmsClientId ClientId, DateOnly RunDate), WmsStockHistoryRun> RunsWithoutLines { get; init; } =
        new Dictionary<(WmsClientId ClientId, DateOnly RunDate), WmsStockHistoryRun>();

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    public List<WmsStockHistoryRun> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string runPath, string? linePath, CancellationToken cancellationToken)
    {
        var rows = await WmsImportSource.ReadAllAsync(runPath, WmsHistoryRunRow.Parse, WmsImportSource.WmsDatabase, false, cancellationToken);

        // Je Lagerkunde und Tag gilt der letzte Lauf (grösster Schlüssel), wie ein zweiter Lauf den ersten ersetzt.
        var last = rows.Where(row => !row.IsDeleted && row.Date is not null)
            .GroupBy(row => (row.ClientId, Day: DateOnly.FromDateTime(row.Date!.Value)))
            .ToDictionary(group => group.Key, group => group.Max(row => row.Id));
        var selected = new Dictionary<int, (WmsClientId Client, DateOnly Day, WmsHistoryRunRow Row)>();
        foreach (var row in rows)
        {
            Report.SourceRows++;
            if (!Run.BelongsToCompany(row) || row.IsDeleted || row.Date is null)
            {
                Report.SkippedDeleted++;
                continue;
            }

            var day = DateOnly.FromDateTime(row.Date.Value);
            if (last[(row.ClientId, day)] != row.Id)
            {
                Run.Findings.Add(SecondRun, WmsHistoryRunRow.IdColumn, row.Id);
                Report.NotImported++;
            }
            else if (!Clients.TryGetValue(row.ClientId, out var client))
            {
                Run.Findings.Add(ClientMissing, WmsHistoryRunRow.IdColumn, row.Id);
                Report.NotImported++;
            }
            else if (ExistingRuns.Contains((client, day)))
            {
                if (linePath is not null && RunsWithoutLines.TryGetValue((client, day), out var present) && present.LegacyId == row.Id)
                {
                    selected[row.Id] = (client, day, row);
                }
                else
                {
                    Report.Unchanged++;
                }
            }
            else
            {
                selected[row.Id] = (client, day, row);
            }
        }

        if (linePath is null)
        {
            await CreateAsync(selected.Values, new Dictionary<int, List<WmsStockHistoryLineData>>(), cancellationToken);
        }
        else
        {
            var pending = new SortedDictionary<int, (WmsClientId Client, DateOnly Day, WmsHistoryRunRow Row)>(selected);
            await foreach (var block in WmsImportSource.ReadBlocksAsync(linePath, WmsHistoryLineRow.Parse, WmsImportSource.WmsDatabase, WmsHistoryImport.BlockSize, row => row.RunId, cancellationToken))
            {
                var lines = block.Where(line => !line.IsDeleted && pending.ContainsKey(line.RunId)).GroupBy(line => line.RunId)
                    .ToDictionary(group => group.Key, group => group.Select(Line).OfType<WmsStockHistoryLineData>().ToList());
                var due = pending.Keys.Where(id => id <= block.Max(line => line.RunId)).ToList();
                await CreateAsync([.. due.Select(id => pending[id])], lines, cancellationToken);
                due.ForEach(id => pending.Remove(id));
            }

            await CreateAsync([.. pending.Values], new Dictionary<int, List<WmsStockHistoryLineData>>(), cancellationToken);
        }

        Run.Finish();
    }

    private WmsStockHistoryLineData? Line(WmsHistoryLineRow row)
    {
        if (!Items.TryGetValue(row.ItemId, out var item))
        {
            Report.Count("Detailzeilen ohne übernommenen Artikel (weggelassen)");
            return null;
        }

        // intMappingID ist die Bestandszeile (Art 7); ihr Fach ist die übergeordnete Zuordnung. Eine inzwischen gelöschte
        // Zuordnung zählt hier (Momentaufnahme), ihr Fach kommt aus dem Löschprotokoll des Exports.
        var (location, cause) = WmsLegacyValues.WmsBin<StorageLocationId>(
            row.MappingId,
            row.MappingType,
            row.MappingParentId,
            false,
            parent => LocationKeys.TryGetValue(parent, out var id) ? new StorageLocationId(id) : null);
        if (location is null)
        {
            Report.Count($"Detailzeilen ohne übernommenes Fach ({WmsLegacyValues.CauseText(cause)}; nur der Text des Orts)");
        }

        return new WmsStockHistoryLineData(item, location, row.LocationCode?.Trim() ?? string.Empty, row.ItemNumber?.Trim() ?? string.Empty, row.ItemName?.Trim() ?? string.Empty, row.Quantity);
    }

    private async Task CreateAsync(
        IEnumerable<(WmsClientId Client, DateOnly Day, WmsHistoryRunRow Row)> runs,
        Dictionary<int, List<WmsStockHistoryLineData>> lines,
        CancellationToken cancellationToken)
    {
        var added = new List<object>();
        foreach (var (client, day, row) in runs)
        {
            if (RunsWithoutLines.TryGetValue((client, day), out var present) && present.LegacyId == row.Id)
            {
                Refill(present, row, lines.GetValueOrDefault(row.Id), added);
                continue;
            }

            try
            {
                var run = WmsStockHistoryRun.Create(WmsStockHistoryRunId.New(), client, day, row.Pallets, row.TotalQuantity, row.LocationCount, lines.GetValueOrDefault(row.Id) ?? [], row.Id);
                Run.Stamp(run, row.Stamp);
                ExistingRuns.Add((client, day));
                Created.Add(run);
                added.Add(run);
                Report.Imported++;
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", WmsHistoryRunRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }

        Report.Batches++;
        if (!Run.DryRun && added.Count > 0)
        {
            await Persist(added, cancellationToken);
        }
    }

    /// <summary>Füllt einen ohne Zeilen übernommenen Lauf mit den Detailzeilen des Altsystems (Summen aus dem Altsystem).</summary>
    private void Refill(WmsStockHistoryRun run, WmsHistoryRunRow row, List<WmsStockHistoryLineData>? lines, List<object> added)
    {
        if (lines is not { Count: > 0 })
        {
            Report.Unchanged++;
            return;
        }

        try
        {
            run.Replace(row.Pallets, row.TotalQuantity, row.LocationCount, lines);
            added.Add(run);
            Report.Updated++;
            Report.Count("Läufe mit Detailzeilen nachgefüllt (--with-lines)");
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); Zeilen nicht nachgefüllt", WmsHistoryRunRow.IdColumn, row.Id);
            Report.Failed++;
        }
    }
}
