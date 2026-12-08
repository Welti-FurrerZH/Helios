using System.Globalization;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt das Lagerjournal (Befehl <c>warehouse-movements [--from-year &lt;jahr, Vorgabe 2020&gt;]</c>; Entwurf
/// Lager 7): <c>tblWarehouseJournal</c> (rund 1.95 Mio. Zeilen) wird <c>stock_movements</c> mit Herkunft
/// «Übernahme». Vorher: <c>items</c>, <c>customers</c>, <c>identity</c>, <c>order-positions</c>,
/// <c>warehouse-locations</c>, <c>warehouse-stock</c>. Danach <c>warehouse-inventories</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Nur nicht gelöschte Zeilen der Firma mit Jahr von <c>dtmMoveDate</c> ab dem Stichjahr; die Menge wie
/// gespeichert, auch 0 und negativ (R-L50 bleibt rechenbar).</item>
/// <item>Ein Vorgang je <c>intQueueID</c> &gt; 0, sonst je Zeile; die Zeilen eines Vorgangs nach
/// <c>intJournalID</c> gezählt. Die Vorgänge sind Namens-UUIDs: ein wiederholter Lauf ergibt dieselben.</item>
/// <item>Der Export wird als Strom gelesen (zwei Durchgänge), in Blöcken zu <see cref="WarehouseMovementImportFlow.BlockSize"/>
/// Zeilen gespeichert; bereits übernommene Zeilen bleiben (Index (tenant_id, legacy_id)).</item>
/// <item>«Gebucht am» ist Datum und Zeit der Bewegung (<c>dtmMoveDate</c> + <c>dtmMoveTime</c>), nicht
/// <c>dtmCreatedDate</c> (Abweichung von Entwurf Lager 3.3): Das Journal des Originals sortiert danach
/// (<c>usp_WARE_GetWarehouseJournal.sql:99</c>), das Journal in Helios nach Valuta und «gebucht am». Das
/// Erstelldatum steht weiter in den Prüfspalten.</item>
/// <item>Der Bericht nennt zusätzlich die Abfrage für die Abnahme von VL-3 (Entwurf Lager 7): Positionen Verkauf
/// und Miete ohne Lagermiete im Status 15 oder 20 an Etappen der letzten 90 Tage, je Art und Status.</item>
/// </list>
/// </remarks>
public static class WarehouseMovementImport
{
    public const string Command = "warehouse-movements";

    public const string JournalFile = "tblWarehouseJournal.json";

    /// <summary>Übernahme mit dem Stichjahr 2020.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, WarehouseMovementOptions.Default, cancellationToken);

    /// <summary>Übernahme mit den Schaltern der Befehlszeile (<c>--from-year</c>).</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        WarehouseMovementOptions options;
        try
        {
            options = WarehouseMovementOptions.Parse(arguments);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return Task.FromResult(1);
        }

        return RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, options, cancellationToken);
    }

    /// <summary>Führt die Übernahme aus; 0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        WarehouseMovementOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        ArgumentNullException.ThrowIfNull(options);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, options, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        WarehouseMovementOptions options,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var path = OrderImportRunner.RequireFile(exportDirectory, JournalFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblWarehouseJournal",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var orders = services.GetRequiredService<OrderDbContext>();
        var flow = new WarehouseMovementImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Options = options,
            Items = await WarehouseImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            Users = await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken),
            Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            Locations = await WarehouseImportLookups.LocationIndexAsync(warehouse, tenantId, cancellationToken),
            LoadExisting = (ids, token) => WarehouseImportLookups.ExistingMovementsAsync(warehouse, tenantId, ids, token),
            LoadPositions = (ids, token) => WarehouseImportLookups.PositionsAsync(orders, tenantId, ids, token),
            LoadBillingCheck = (from, to, token) => WarehouseImportLookups.BillingCheckAsync(orders, tenantId, from, to, token),
            Persist = async (movements, token) =>
            {
                warehouse.AddRange(movements);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
            },
        };

        await flow.RunAsync(path, cancellationToken);
        return report;
    }
}

/// <summary>
/// Ablauf von <c>warehouse-movements</c> ohne Datenbank: Nachschlagen und Speichern kommen von aussen, damit
/// Stichjahr, Vorgänge, Rücknahme, Pfade, Zählung und Wiederholbarkeit ohne Datenbank prüfbar sind.
/// </summary>
internal sealed class WarehouseMovementImportFlow
{
    public const int BlockSize = 5000;

    public const string PositionMissing = "Bewegungen mit Auftragsposition ohne übernommene Position";

    public const string BillingCheckTitle = "VL-3 (Abnahme): Positionen Verkauf und Miete ohne Lagermiete im Status 15 oder 20";

    private const string Column = LegacyWarehouseJournalRow.IdColumn;

    public required OrderImportRun Run { get; init; }

    public required WarehouseMovementOptions Options { get; init; }

    /// <summary><c>intItemID</c> → Id des Artikels.</summary>
    public required IReadOnlyDictionary<int, Guid> Items { get; init; }

    /// <summary><c>intUserID</c> → Id des Benutzers.</summary>
    public required IReadOnlyDictionary<int, Guid> Users { get; init; }

    /// <summary><c>intCustomerID</c> → Id des Kunden.</summary>
    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    public required WarehouseLocationIndex Locations { get; init; }

    /// <summary>Alte Schlüssel eines Blocks, die schon übernommen sind.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlySet<int>>> LoadExisting { get; init; }

    /// <summary>Auftragspositionen eines Blocks nach altem Schlüssel.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, WarehousePositionTarget>>> LoadPositions { get; init; }

    /// <summary>Fügt die Bewegungen eines Blocks hinzu und speichert (nicht im Probelauf).</summary>
    public required Func<IReadOnlyList<StockMovement>, CancellationToken, Task> Persist { get; init; }

    /// <summary>VL-3: Positionen je Art und Status an Etappen mit Datum von … bis …; ohne entfällt die Zeile im Bericht.</summary>
    public Func<DateOnly, DateOnly, CancellationToken, Task<IReadOnlyList<WarehouseBillingCount>>>? LoadBillingCheck { get; init; }

    /// <summary>Die angelegten Bewegungen in <see cref="Created"/> behalten (nur für Prüfungen; sonst bleibt der Speicher klein).</summary>
    public bool KeepCreated { get; init; }

    /// <summary>Die in diesem Lauf angelegten Bewegungen, nur mit <see cref="KeepCreated"/>.</summary>
    public List<StockMovement> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string path, CancellationToken cancellationToken)
    {
        Report.Count("Stichjahr (--from-year)", Options.FromYear);

        // Erster Durchgang: Format, eindeutige Schlüssel und Sortierung nach intJournalID, bevor etwas gespeichert wird.
        var last = int.MinValue;
        var scan = await OrderRowReader.ScanAsync(
            path,
            LegacyWarehouseJournalRow.Parse,
            Column,
            Run.BelongsToCompany,
            null,
            row =>
            {
                if (row.Id <= last)
                {
                    throw new InvalidDataException(
                        $"Der Export '{Path.GetFileName(path)}' ist nicht nach {Column} sortiert; die Abfrage unter exports/ sortiert ihn, bitte unverändert ausführen.");
                }

                last = row.Id;
            },
            cancellationToken);
        Report.Count("tblWarehouseJournal: Quellzeilen", scan.Rows);
        Report.SourceRows += scan.Rows;

        // Zweiter Durchgang in Blöcken. Die Zeilennummer im Vorgang zählt jede Zeile der Firma (auch gelöschte
        // und vor dem Stichjahr), damit sie bei einem späteren Lauf mit anderem Stichjahr gleich bleibt.
        var lineCounters = new Dictionary<int, int>();
        await foreach (var block in OrderRowReader.ReadBlocksAsync(path, LegacyWarehouseJournalRow.Parse, BlockSize, null, cancellationToken))
        {
            var candidates = new List<(LegacyWarehouseJournalRow Row, int Line, DateOnly ValueDate)>(block.Count);
            foreach (var row in block)
            {
                if (!Run.BelongsToCompany(row))
                {
                    Report.OtherCompany++;
                    continue;
                }

                var line = 1;
                if (row.QueueId > 0)
                {
                    line = lineCounters.GetValueOrDefault(row.QueueId) + 1;
                    lineCounters[row.QueueId] = line;
                }

                if (row.IsDeleted)
                {
                    Report.SkippedDeleted++;
                    continue;
                }

                if (WarehouseLegacyValues.ValueDate(row.MoveDate, row.Stamp.CreatedAt) is not { } valueDate)
                {
                    Report.NotImported++;
                    Run.Findings.Add("Bewegung ohne Datum und ohne Erstelldatum; nicht übernommen", Column, row.Id);
                    continue;
                }

                if (!Options.Includes(valueDate.Year))
                {
                    Report.Count("vor dem Stichjahr --from-year (bleibt im Altsystem)");
                    continue;
                }

                candidates.Add((row, line, valueDate));
            }

            if (candidates.Count == 0)
            {
                continue;
            }

            var existing = await LoadExisting([.. candidates.Select(candidate => candidate.Row.Id)], cancellationToken);
            var positions = await LoadPositions(
                RentImportLookups.Keys(candidates.Where(candidate => !existing.Contains(candidate.Row.Id)).Select(candidate => candidate.Row.PositionId)),
                cancellationToken);
            var created = new List<StockMovement>(candidates.Count);
            foreach (var (row, line, valueDate) in candidates)
            {
                if (existing.Contains(row.Id))
                {
                    Report.Unchanged++;
                    continue;
                }

                if (Map(row, line, valueDate, positions) is { } movement)
                {
                    created.Add(movement);
                }
            }

            if (KeepCreated)
            {
                Created.AddRange(created);
            }

            if (!Run.DryRun && created.Count > 0)
            {
                await Persist(created, cancellationToken);
                Report.Batches++;
            }
        }

        await ReportBillingCheckAsync(cancellationToken);
        Run.Finish();
    }

    /// <summary>
    /// VL-3 (Entwurf Lager 7 «Prüfung im Bericht»): Wie viele Positionen wären nach der Umstellung der Grenzen auf 21
    /// erst nach Auslagerung oder Lieferscheindruck fakturierbar? Etappen der letzten 90 Tage bis heute (Schweizer Datum).
    /// </summary>
    private async Task ReportBillingCheckAsync(CancellationToken cancellationToken)
    {
        if (LoadBillingCheck is null)
        {
            return;
        }

        var today = RentalValues.SwissDate(Run.Now);
        var from = today.AddDays(-WarehouseImportLookups.BillingCheckDays);
        var counts = await LoadBillingCheck(from, today, cancellationToken);
        var parts = counts
            .OrderBy(count => count.GroupTypeNumber)
            .ThenBy(count => count.Status)
            .Select(count => string.Create(
                CultureInfo.InvariantCulture,
                $"{(count.GroupTypeNumber == 1 ? "Verkauf" : "Miete")} {count.Status}: {count.Positions}"))
            .ToList();
        var detail = parts.Count == 0 ? string.Empty : " (" + string.Join(", ", parts) + ")";
        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"{BillingCheckTitle} an Etappen vom {from:dd.MM.yyyy} bis {today:dd.MM.yyyy}: {counts.Sum(count => count.Positions)}{detail}."));
    }

    /// <summary>Setzt eine Zeile um; <c>null</c>, wenn sie nicht übernommen wird (gezählt).</summary>
    private StockMovement? Map(
        LegacyWarehouseJournalRow row,
        int line,
        DateOnly valueDate,
        IReadOnlyDictionary<int, WarehousePositionTarget> positions)
    {
        if (WarehouseLegacyValues.MovementKind(row.MoveType) is not { } kind)
        {
            Report.NotImported++;
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"nicht übernommen: Bewegungsart {row.MoveType}"));
            return null;
        }

        if (row.ItemId <= 0)
        {
            Report.NotImported++;
            Run.Findings.Add("Bewegung ohne Artikel (intItemID 0); nicht übernommen", Column, row.Id);
            return null;
        }

        if (!Items.TryGetValue(row.ItemId, out var itemId))
        {
            Report.Failed++;
            Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.NotTaken, row.ItemId, Column, row.Id);
            return null;
        }

        var from = Side(row.WarehouseFrom, row.FloorFrom, row.RackFrom, row.BinFrom);
        var to = Side(row.WarehouseTo, row.FloorTo, row.RackTo, row.BinTo);
        Guid? positionId = null;
        Guid? orderId = null;
        Guid? taskId = null;
        if (row.PositionId > 0)
        {
            if (positions.TryGetValue(row.PositionId, out var position))
            {
                positionId = position.Id;
                orderId = position.OrderId;
                taskId = position.TaskId;
                if (position.IsDeleted)
                {
                    Report.Count("Auftragsposition im neuen System gelöscht; Verweis übernommen");
                }
            }
            else
            {
                Report.Count(PositionMissing);
                Run.Findings.Missing("intOrderDID", "Auftragsposition", OrderImportRun.TakenWithout, row.PositionId, Column, row.Id);
            }
        }

        var text = (row.Text ?? string.Empty).Trim();
        if (text.Length > WarehouseValues.MovementTextMaxLength)
        {
            Run.Findings.Add(
                string.Create(CultureInfo.InvariantCulture, $"Text länger als {WarehouseValues.MovementTextMaxLength} Zeichen; gekürzt"),
                Column,
                row.Id);
        }

        var isReturn = WarehouseLegacyValues.IsReturn(kind, row.PositionId, row.Text);
        var draft = new StockMovementDraft(
            WarehouseLegacyValues.BookingId(Run.TenantId, row.QueueId, row.Id),
            line,
            kind,
            itemId,
            row.Quantity,
            from.LocationId,
            from.Path,
            to.LocationId,
            to.Path,
            valueDate,
            Run.Reference(Users, row.UserId, "intUserID", "Benutzer", Column, row.Id, record: true),
            Run.Reference(Customers, row.CustomerId, "intCustomerID", "Kunde", Column, row.Id, record: true),
            orderId,
            taskId,
            positionId,
            isReturn,
            StockMovementOrigin.Migration,
            null,
            text,
            NeedsOrderSync: false);
        // «Gebucht am» = Datum und Zeit der Bewegung wie die Sortierung des Original-Journals
        // (usp_WARE_GetWarehouseJournal.sql:99), nicht dtmCreatedDate (Abweichung von Entwurf Lager 3.3).
        var movement = StockMovement.Record(
            StockMovementId.New(),
            draft,
            RentLegacyValues.MovedAt(row.MoveDate, row.MoveTime, row.Stamp.CreatedAt, Run.Now),
            row.Id,
            row.UserName ?? (row.UserId > 0 ? LegacyJson.LegacyUserPrefix + row.UserId.ToString(CultureInfo.InvariantCulture) : string.Empty));
        Run.Stamp(movement, row.Stamp);
        Report.Imported++;
        Report.Count(string.Create(CultureInfo.InvariantCulture, $"Bewegungen {valueDate.Year}, Art {(int)kind} ({KindName(kind)})"));
        if (row.Quantity == 0m)
        {
            Report.Count("Menge 0 (unverändert übernommen)");
        }
        else if (row.Quantity < 0m)
        {
            Report.Count("Menge negativ (unverändert übernommen)");
        }

        if (isReturn)
        {
            Report.Count("Rücknahmen (Einlagern mit Auftragsposition oder «Rücknahme auf Auftrag»)");
        }

        return movement;
    }

    /// <summary>
    /// Quelle oder Ziel (Entwurf Lager 7): das Fach über <c>intWBinID</c>; ohne Fach (0 oder nicht übernommen)
    /// kein Ort und der Pfad aus Lager, Stockwerk und Gestell, soweit bekannt.
    /// </summary>
    private (StorageLocationId? LocationId, string Path) Side(int warehouseId, int floorId, int rackId, int binId)
    {
        if (binId > 0)
        {
            if (Locations.ByElement(StorageLocationKind.Bin, binId) is { } bin)
            {
                return (bin.Id, Locations.PathOf(bin.Id));
            }

            Report.Count("Fach der Bewegung nicht übernommen; ohne Ort, Pfad soweit bekannt");
        }

        var nearest = Locations.ByElement(StorageLocationKind.Rack, rackId)
            ?? Locations.ByElement(StorageLocationKind.Floor, floorId)
            ?? Locations.ByElement(StorageLocationKind.Warehouse, warehouseId);
        return (null, nearest is null ? string.Empty : Locations.PathOf(nearest.Id));
    }

    private static string KindName(StockMovementKind kind) => kind switch
    {
        StockMovementKind.Inbound => "Einlagern",
        StockMovementKind.Outbound => "Auslagern",
        _ => "Umlagern",
    };
}
