using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt Seriennummern, ihr Journal und die Etikettenzähler des WMS (Befehl <c>wms-serials</c>; Entwurf 7.1, 7.3,
/// 8.8). Vorher: <c>wms-items</c>, <c>wms-locations</c>, <c>wms-stock</c>. Das Fach ist das Eltern-Mapping der
/// Bestandszeile (Typ 7); Zeilenverweise auf Kundenartikel-Zeilen setzt <c>wms-orders</c> nach. Zähler
/// <c>wms-serial-label:&lt;Nr&gt;</c> = grösster Wert aus <c>xst_AutoId</c> und höchster übernommener Etikettennummer.
/// </summary>
public static class WmsSerialImport
{
    public const string Command = "wms-serials";

    public const string SerialFile = "WMS_tblItemSerialNo.json";

    public const string JournalFile = "WMS_tblItemSerialNoJournal.json";

    public const string CounterFile = "WMS_xst_AutoId.json";

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var serialPath = OrderImportRunner.RequireFile(exportDirectory, SerialFile);
        var journalPath = OrderImportRunner.RequireFile(exportDirectory, JournalFile);
        var counterPath = OrderImportRunner.RequireFile(exportDirectory, CounterFile);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport { Command = Command, Tables = "tblItemSerialNo, tblItemSerialNoJournal, xst_AutoId (ITEMSERIAL_*) des WMS", DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var clients = await warehouse.Set<WmsClient>().IgnoreQueryFilters().AsNoTracking()
            .Where(client => client.TenantId == tenantId).Take(WmsImportLookups.MaxMasterRows)
            .Select(client => new { client.Id, client.Number }).ToListAsync(cancellationToken);
        var items = await warehouse.Set<WmsItem>().IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null).Take(WmsImportLookups.MaxMasterRows)
            .Select(item => new { LegacyId = item.LegacyId!.Value, item.Id, item.ClientId, item.HasSerialNumbers }).ToListAsync(cancellationToken);
        var clientNumbers = clients.ToDictionary(client => client.Id, client => client.Number);
        var locationKeys = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Location, cancellationToken);
        var flow = SerialImportStore.Flow(services, warehouse, tenantId, new OrderImportRun(tenantId, dryRun, legacyCompanyId, report), DataOrigin.Wms);
        flow.Items = items.ToDictionary(item => item.LegacyId, item => new SerialItem(item.Id.Value, item.ClientId, item.HasSerialNumbers, clientNumbers.GetValueOrDefault(item.ClientId)));
        flow.Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken);
        flow.Bin = row => WmsLegacyValues.WmsBin(row.MappingId, row.MappingType, row.MappingParentId, row.IsMappingDeleted, parent => locationKeys.TryGetValue(parent, out var id) ? new StorageLocationId(id) : (StorageLocationId?)null);
        flow.RaiseCounter = (key, value, token) => warehouse.Database.ExecuteSqlRawAsync(RentHistoryCounterImport.UpsertSqlFor(warehouse), [tenantId, key, value], token);
        await flow.RunAsync(serialPath, journalPath, counterPath, cancellationToken);
        return report;
    }
}

/// <summary>Artikel einer Seriennummer: Id, Lagerkunde (nur WMS), «mit Seriennummern», Nummer des Lagerkunden.</summary>
internal sealed record SerialItem(Guid Id, WmsClientId? ClientId, bool HasSerialNumbers, int ClientNumber);

/// <summary>Datenbankzugriffe der Seriennummer-Übernahmen (je Block über (tenant_id, origin, legacy_id)).</summary>
internal static class SerialImportStore
{
    public static SerialImportFlow Flow(IServiceProvider services, WarehouseDbContext warehouse, Guid tenantId, OrderImportRun run, DataOrigin origin) => new()
    {
        Run = run,
        Origin = origin,
        ExistingSerialsAsync = async (legacyIds, token) => await warehouse.Set<SerialNumber>().IgnoreQueryFilters().AsNoTracking()
            .Where(serial => serial.TenantId == tenantId && serial.Origin == origin && serial.LegacyId != null && legacyIds.Contains(serial.LegacyId.Value))
            .Select(serial => new { LegacyId = serial.LegacyId!.Value, serial.Id, serial.ItemId })
            .ToDictionaryAsync(serial => serial.LegacyId, serial => (serial.Id, serial.ItemId), token),
        ExistingJournalAsync = async (legacyIds, token) => [.. await warehouse.Set<SerialJournalEntry>().IgnoreQueryFilters().AsNoTracking()
            .Where(entry => entry.TenantId == tenantId && entry.Origin == origin && entry.LegacyId != null && legacyIds.Contains(entry.LegacyId.Value))
            .Select(entry => entry.LegacyId!.Value)
            .ToListAsync(token)],
        Persist = async (added, token) =>
        {
            warehouse.AddRange(added);
            await warehouse.SaveChangesAsync(token);
            warehouse.ChangeTracker.Clear();
        },
        RaiseCounter = (_, _, _) => Task.FromResult(0),
        Bin = _ => (null, WmsSerialBinCause.Empty),
        Items = new Dictionary<int, SerialItem>(),
        Customers = new Dictionary<int, Guid>(),
    };

    /// <summary>
    /// Mietzeilen eines Blocks nach altem Schlüssel: Id und «offen» (nicht abgeschlossen, nicht gelöscht; Stichjahr des
    /// ERP-Journals, Q-WK-3). Je 2'000 Schlüssel eine Abfrage über den Index (tenant_id, legacy_id).
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, SerialRentLine>> RentLinesAsync(
        WarehouseDbContext warehouse,
        Guid tenantId,
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, SerialRentLine>();
        foreach (var block in legacyIds.Where(id => id > 0).Distinct().Chunk(WmsImportLookups.KeyBlock))
        {
            var rows = await warehouse.Set<RentAccountLine>().IgnoreQueryFilters().AsNoTracking()
                .Where(line => line.TenantId == tenantId && line.LegacyId != null && block.Contains(line.LegacyId.Value))
                .OrderBy(line => line.LegacyId)
                .Take(block.Length)
                .Select(line => new { LegacyId = line.LegacyId!.Value, line.Id, line.IsClosed, line.IsDeleted })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                map.TryAdd(row.LegacyId, new SerialRentLine(row.Id.Value, !row.IsClosed && !row.IsDeleted));
            }
        }

        return map;
    }
}

/// <summary>Mietzeile einer Journalzeile: Id und ob sie offen ist (Q-WK-3).</summary>
internal readonly record struct SerialRentLine(Guid Id, bool IsOpen);

/// <summary>Ablauf der Seriennummer-Übernahmen (ERP und WMS) ohne Datenbank.</summary>
internal sealed class SerialImportFlow
{
    public const string ItemMissing = "Artikel nicht übernommen; Seriennummer nicht übernommen";

    public const string StateUnknown = "Zustand (intStatus) unbekannt; nicht übernommen";

    public const string Duplicate = "Seriennummer doppelt (gleiche Herkunft, nicht gelöscht); die erste behält sie, diese gelöscht übernommen";

    public const string SerialMissing = "Seriennummer nicht übernommen; Journalzeile nicht übernommen";

    public const string MoveUnknown = "Bewegungsart (intMoveType) unbekannt; nicht übernommen";

    public const int BlockSize = 5_000;

    public required OrderImportRun Run { get; init; }

    public required DataOrigin Origin { get; init; }

    public int FromYear { get; set; } = WarehouseLegacyValues.DefaultFromYear;

    public required IReadOnlyDictionary<int, SerialItem> Items { get; set; }

    public required IReadOnlyDictionary<int, Guid> Customers { get; set; }

    /// <summary>Mietzeilen nach altem Schlüssel je Block (Id, offen); nur das ERP-Journal verweist auf Mietzeilen.</summary>
    public Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, SerialRentLine>>> RentLinesAsync { get; set; } =
        (_, _) => Task.FromResult<IReadOnlyDictionary<int, SerialRentLine>>(new Dictionary<int, SerialRentLine>());

    /// <summary>Auftragspositionen nach altem Schlüssel (nur ERP; je Block).</summary>
    public Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, Guid>>> PositionsAsync { get; set; } =
        (_, _) => Task.FromResult<IReadOnlyDictionary<int, Guid>>(new Dictionary<int, Guid>());

    /// <summary>Fach und Ursache aus der Zuordnung einer Zeile (WMS: Eltern-Mapping des Typs 7; ERP: <c>LegacyMappingId</c>).</summary>
    public required Func<WmsSerialRow, (StorageLocationId? Location, WmsSerialBinCause Cause)> Bin { get; set; }

    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<Dictionary<int, (SerialNumberId Id, Guid ItemId)>>> ExistingSerialsAsync { get; init; }

    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<HashSet<int>>> ExistingJournalAsync { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    public required Func<string, long, CancellationToken, Task<int>> RaiseCounter { get; set; }

    /// <summary>Gehobene Zähler (Schlüssel → Wert), für Bericht und Tests.</summary>
    public SortedDictionary<string, long> Counters { get; } = new(StringComparer.Ordinal);

    private string Database => Origin == DataOrigin.Wms ? WmsImportSource.WmsDatabase : WmsImportSource.ErpDatabase;

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string serialPath, string journalPath, string? counterPath, CancellationToken cancellationToken)
    {
        var serials = await WmsImportSource.ReadAllAsync(serialPath, WmsSerialRow.Parse, Database, false, cancellationToken);
        var labels = ImportSerials(serials, out var known);
        await ImportSerialBlocksAsync(serials, known, cancellationToken);
        await ImportJournalAsync(journalPath, known, cancellationToken);
        if (counterPath is not null)
        {
            await RaiseCountersAsync(counterPath, labels, cancellationToken);
        }

        Run.Finish();
    }

    private Dictionary<int, long> ImportSerials(List<WmsSerialRow> rows, out Dictionary<int, (SerialNumberId Id, Guid ItemId)> known)
    {
        known = [];
        var labels = new Dictionary<int, long>();
        foreach (var row in rows.Where(row => Items.TryGetValue(row.ItemId, out var item) && item.ClientNumber > 0))
        {
            var item = Items[row.ItemId];
            if (WmsLegacyValues.LabelCounter(row.Number, item.ClientNumber) is { } label && label > labels.GetValueOrDefault(item.ClientNumber))
            {
                labels[item.ClientNumber] = label;
            }
        }

        return labels;
    }

    private async Task ImportSerialBlocksAsync(List<WmsSerialRow> rows, Dictionary<int, (SerialNumberId Id, Guid ItemId)> known, CancellationToken cancellationToken)
    {
        var duplicates = WmsLegacyValues.Duplicates(rows
            .Where(row => Items.ContainsKey(row.ItemId))
            .Select(row => (row.Id, WmsLegacyValues.SerialNumberText(row.Number), row.IsDeleted, KindOf(row))));
        foreach (var block in rows.Chunk(BlockSize))
        {
            var existing = await ExistingSerialsAsync([.. block.Select(row => row.Id)], cancellationToken);
            var positions = Origin == DataOrigin.Erp
                ? await PositionsAsync([.. block.Select(row => row.OrderLineId).Where(id => id > 0).Distinct()], cancellationToken)
                : new Dictionary<int, Guid>();
            var added = new List<object>();
            foreach (var row in block)
            {
                Report.SourceRows++;
                if (!Run.BelongsToCompany(row))
                {
                    Report.OtherCompany++;
                    continue;
                }

                if (existing.TryGetValue(row.Id, out var present))
                {
                    known[row.Id] = present;
                    Report.Unchanged++;
                    continue;
                }

                if (!Items.TryGetValue(row.ItemId, out var item))
                {
                    Run.Findings.Add(ItemMissing, WmsSerialRow.IdColumn, row.Id);
                    Report.NotImported++;
                    continue;
                }

                var kind = KindOf(row);
                if (WmsLegacyValues.State(row.Status) is not { } state)
                {
                    Run.Findings.Add(StateUnknown, WmsSerialRow.IdColumn, row.Id);
                    Report.NotImported++;
                    continue;
                }

                StorageLocationId? location = null;
                if (kind == SerialKind.Serial)
                {
                    var (bin, cause) = Bin(row);
                    location = bin;
                    if (bin is null && state is SerialState.InStock or SerialState.InStockReturned && !row.IsDeleted)
                    {
                        Report.Count($"an Lager ohne Fach (Zustand {(int)state}): {WmsLegacyValues.CauseText(cause)}");
                    }
                }
                else
                {
                    state = SerialState.Captured;
                    Report.Count("Artikelcodes (Artikel ohne Seriennummern): ohne Ort und Zustand");
                }

                try
                {
                    var serial = SerialNumber.Import(SerialNumberId.New(), new SerialImportData(
                        Origin,
                        kind,
                        WmsLegacyValues.SerialNumberText(row.Number),
                        item.Id,
                        item.ClientId,
                        state,
                        location,
                        null,
                        Origin == DataOrigin.Erp && positions.TryGetValue(row.OrderLineId, out var position) ? position : null,
                        row.IsPrinted,
                        row.Id));
                    Run.Stamp(serial, row.Stamp);
                    if (row.IsDeleted || duplicates.ContainsKey(row.Id))
                    {
                        if (!row.IsDeleted)
                        {
                            Run.Findings.Add(Duplicate, WmsSerialRow.IdColumn, row.Id);
                        }

                        serial.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                        Report.MarkedDeleted++;
                    }
                    else
                    {
                        Report.Imported++;
                    }

                    known[row.Id] = (serial.Id, item.Id);
                    added.Add(serial);
                }
                catch (BusinessRuleViolationException exception)
                {
                    Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", WmsSerialRow.IdColumn, row.Id);
                    Report.Failed++;
                }
            }

            Report.Batches++;
            if (!Run.DryRun && added.Count > 0)
            {
                await Persist(added, cancellationToken);
            }
        }
    }

    private SerialKind KindOf(WmsSerialRow row) =>
        WmsLegacyValues.Kind(row.ItemHasSerialNumbers ?? (Items.TryGetValue(row.ItemId, out var item) && item.HasSerialNumbers));

    private async Task ImportJournalAsync(string path, Dictionary<int, (SerialNumberId Id, Guid ItemId)> known, CancellationToken cancellationToken)
    {
        await foreach (var block in WmsImportSource.ReadBlocksAsync(path, WmsSerialJournalRow.Parse, Database, BlockSize, row => row.SerialId, cancellationToken))
        {
            var rentKeys = block.Select(row => row.RentAccountLineId).Where(id => id > 0).Distinct().ToList();
            var rentLines = rentKeys.Count == 0 ? new Dictionary<int, SerialRentLine>() : await RentLinesAsync(rentKeys, cancellationToken);
            var openRentLines = rentLines.Where(entry => entry.Value.IsOpen).Select(entry => entry.Key).ToHashSet();
            var rentIds = rentLines.ToDictionary(entry => entry.Key, entry => entry.Value.Id);
            var selected = Origin == DataOrigin.Erp
                ? [.. block.GroupBy(row => row.SerialId).SelectMany(group => WmsLegacyValues.SelectErpJournal([.. group.OrderBy(row => row.Id)], FromYear, openRentLines))]
                : block;
            Report.Count("Journal: Zeilen im Export", block.Count);
            Report.Count("Journal: vor dem Stichjahr weggelassen", block.Count - selected.Count);
            var existing = await ExistingJournalAsync([.. selected.Select(row => row.Id)], cancellationToken);
            var positions = Origin == DataOrigin.Erp
                ? await PositionsAsync([.. selected.Select(row => row.OrderLineId).Where(id => id > 0).Distinct()], cancellationToken)
                : new Dictionary<int, Guid>();
            var added = new List<object>();
            foreach (var row in selected)
            {
                AddJournal(row, known, existing, positions, rentIds, added);
            }

            if (!Run.DryRun && added.Count > 0)
            {
                await Persist(added, cancellationToken);
            }
        }
    }

    private void AddJournal(
        WmsSerialJournalRow row,
        Dictionary<int, (SerialNumberId Id, Guid ItemId)> known,
        HashSet<int> existing,
        IReadOnlyDictionary<int, Guid> positions,
        IReadOnlyDictionary<int, Guid> rentLines,
        List<object> added)
    {
        if (row.IsDeleted || !Run.BelongsToCompany(row))
        {
            Report.Count("Journal: gelöscht oder andere Firma");
            return;
        }

        if (existing.Contains(row.Id))
        {
            Report.Count("Journal: schon übernommen");
            return;
        }

        if (!known.TryGetValue(row.SerialId, out var serial))
        {
            Run.Findings.Add(SerialMissing, WmsSerialJournalRow.IdColumn, row.Id);
            return;
        }

        if (WmsLegacyValues.Move(row.MoveType) is not { } move || WmsLegacyValues.State(row.Status) is not { } state)
        {
            Run.Findings.Add(MoveUnknown, WmsSerialJournalRow.IdColumn, row.Id);
            return;
        }

        var (location, _) = Bin(new WmsSerialRow
        {
            Id = row.SerialId,
            MappingId = row.MappingId,
            MappingType = row.MappingType,
            MappingParentId = row.MappingParentId,
        });
        try
        {
            var entry = SerialJournalEntry.Import(Guid.CreateVersion7(), serial.Id, new SerialJournalData(
                Origin,
                serial.ItemId,
                move,
                state,
                1m,
                location,
                Run.Reference(rentLines, row.RentAccountLineId, "intRentAccountDID", "Mietzeile", WmsSerialJournalRow.IdColumn, row.Id, true),
                Origin == DataOrigin.Erp && positions.TryGetValue(row.OrderLineId, out var position) ? position : null,
                null,
                Run.Reference(Customers, row.CustomerId, "intCustomerID", "Kunde", WmsSerialJournalRow.IdColumn, row.Id, true),
                WmsImportIds.SerialBooking(Run.TenantId, Origin, row.QueueId),
                row.AssetNumber?.Trim() ?? string.Empty,
                row.Remarks?.Trim() ?? string.Empty,
                Math.Max(0, row.ReadCount),
                row.CreatedAt is { } at ? OrderImportRun.ToOffset(at) : Run.Now,
                OrderImportRun.LimitUser(row.CreatedByName ?? string.Empty),
                row.Id,
                row.QueueId > 0 ? row.QueueId : null));

            // Zeitpunkt und Benutzer der Bewegung setzt Import (CreatedAt ist der Zeitpunkt der Bewegung, Index
            // (serial_number_id, created_at)); das Journal hat keine Änderungs-Angaben. Nur der Mandant fehlt noch.
            entry.SetTenant(Run.TenantId);
            added.Add(entry);
            Report.Count("Journal: übernommen");
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", WmsSerialJournalRow.IdColumn, row.Id);
            Report.Failed++;
        }
    }

    private async Task RaiseCountersAsync(string counterPath, Dictionary<int, long> labels, CancellationToken cancellationToken)
    {
        var rows = await WmsImportSource.ReadAllAsync(counterPath, WmsCounterRow.Parse, Database, true, cancellationToken);
        foreach (var row in rows)
        {
            if (WmsLegacyValues.ClientNumberOfLegacyCounter(row.TableName) is { } number && row.Value > labels.GetValueOrDefault(number))
            {
                labels[number] = row.Value;
            }
        }

        foreach (var (number, value) in labels.OrderBy(entry => entry.Key))
        {
            var key = WmsLegacyValues.LabelCounterKey(number);
            Counters[key] = value;
            if (!Run.DryRun)
            {
                await RaiseCounter(key, value, cancellationToken);
            }
        }

        Report.Count("Etikettenzähler gehoben (nie gesenkt)", Counters.Count);
    }
}
