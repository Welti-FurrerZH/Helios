using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Lageraufträge (Befehl <c>wms-orders [--create-missing]</c>; Entwurf 7.3): <c>tblOrder</c>,
/// <c>tblOrderTask</c> und die Kundenartikel-Zeilen von <c>tblOrderDetail</c> werden <c>wms_orders</c>,
/// <c>wms_tasks</c>, <c>wms_order_lines</c> an den übernommenen ERP-Aufträgen und -Etappen (Zuordnungen «order»,
/// «task», «position»). Ein schon übernommener Auftrag wird nachgeführt (fehlende Etappen und Zeilen, Stand, gelieferte
/// Mengen, Sperre; Stichtag, Entwurf 7.4). Danach verknüpft der Befehl Seriennummern und Seriennummer-Journal des WMS
/// mit ihrer Kundenartikel-Zeile bzw. über <c>intReferenceOrderDID</c> mit der ERP-Position (<c>WMS_tblItemSerialNo.json</c>,
/// <c>WMS_tblItemSerialNoJournal.json</c>, falls vorhanden). Vorher: <c>orders</c>, <c>order-tasks</c>,
/// <c>order-positions</c>, <c>wms-clients</c>, <c>wms-items</c>, <c>wms-serials</c>. Mit <c>--create-missing</c> entstehen
/// WMS-Aufträge ohne ERP-Gegenstück (<c>intReferenceOrderID = 0</c>) über <c>CreateWarehouseOrder</c> im Monatsdossier des
/// Lagerkunden (<see cref="WmsOrderCreateSteps"/>; RequestId = UUID v5 aus «wms-order» und <c>intOrderID</c>). Je
/// übernommenem Lagerauftrag entstehen die Portaldaten aus Kopf, Etappe 1 und <c>WMS_tblOrderAddress.json</c>; unberührte
/// werden nachgeführt (<see cref="WmsOrderPortalStep"/>; Nachzug W6, K1).
/// </summary>
public static class WmsOrderImport
{
    public const string Command = "wms-orders";

    public const string OrderFile = "WMS_tblOrder.json";

    public const string TaskFile = "WMS_tblOrderTask.json";

    public const string DetailFile = "WMS_tblOrderDetail.json";

    public const string AddressFile = WmsOrderPortalStep.AddressFile;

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
        var orderPath = OrderImportRunner.RequireFile(exportDirectory, OrderFile);
        var taskPath = OrderImportRunner.RequireFile(exportDirectory, TaskFile);
        var detailPath = OrderImportRunner.RequireFile(exportDirectory, DetailFile);
        var addressPath = OrderImportRunner.RequireFile(exportDirectory, AddressFile);
        var serialPath = Path.Combine(Path.GetFullPath(exportDirectory), WmsSerialImport.SerialFile);
        var journalPath = Path.Combine(Path.GetFullPath(exportDirectory), WmsSerialImport.JournalFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport { Command = Command, Tables = "tblOrder, tblOrderTask, tblOrderDetail, tblOrderAddress des WMS", DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var orderContext = services.GetRequiredService<OrderDbContext>();
        var keys = new Dictionary<string, WmsKeyBook>(StringComparer.Ordinal);
        foreach (var entity in new[] { WmsLegacyEntities.Order, WmsLegacyEntities.Task, WmsLegacyEntities.Position })
        {
            keys[entity] = new WmsKeyBook(entity, await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, entity, cancellationToken));
        }

        var clients = await warehouse.Set<WmsClient>().IgnoreQueryFilters().AsNoTracking().Include(nameof(WmsClient.Branches))
            .Where(client => client.TenantId == tenantId && client.LegacyId != null).Take(WmsImportLookups.MaxMasterRows).ToListAsync(cancellationToken);

        // Übernommene Lageraufträge mit Etappen und Zeilen (verfolgt; rund 6'300 Aufträge, 24'000 Positionen im
        // Altsystem): Index (tenant_id, legacy_id) und die Fremdschlüssel der Etappen und Zeilen.
        var existing = WmsImportLookups.Limit(
            await warehouse.Set<WmsOrder>().IgnoreQueryFilters()
                .Include(order => order.Tasks.Where(task => !task.IsDeleted))
                .Include(order => order.Lines.Where(line => !line.IsDeleted))
                .Where(order => order.TenantId == tenantId && order.LegacyId != null)
                .OrderBy(order => order.LegacyId)
                .Take(WmsImportLookups.MaxMasterRows + 1)
                .AsSplitQuery()
                .ToListAsync(cancellationToken),
            WmsImportLookups.MaxMasterRows,
            "Lageraufträge");

        // Index (tenant_id, order_id) bzw. (tenant_id, task_id) eindeutig; auch Aufträge ohne alten Schlüssel.
        var usedOrders = await warehouse.Set<WmsOrder>().IgnoreQueryFilters().AsNoTracking()
            .Where(order => order.TenantId == tenantId).OrderBy(order => order.OrderId).Take(WmsImportLookups.MaxKeys)
            .Select(order => order.OrderId).ToListAsync(cancellationToken);
        var usedTasks = await warehouse.Set<WmsTask>().IgnoreQueryFilters().AsNoTracking()
            .Where(task => task.TenantId == tenantId).OrderBy(task => task.TaskId).Take(WmsImportLookups.MaxKeys)
            .Select(task => task.TaskId).ToListAsync(cancellationToken);

        // --create-missing: Name1 des Monatsdossiers wie der Host (Helios:Warehouse:Wms:MonthDossierName, WR-55); angelegt
        // wird nur ohne --dry-run (Monatsdossier, CreateWarehouseOrder, Verknüpfung; je Auftrag sofort gespeichert).
        var template = options.CreateMissing
            ? WmsOrderCreatePlanner.Template(services.GetService<IConfiguration>()?[WmsOrderCreatePlanner.TemplateKey])
            : WmsOrderCreatePlanner.Template(null);
        var steps = options.CreateMissing && !dryRun ? new WmsOrderCreateSteps(services) : null;
        var flow = new WmsOrderImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Options = options,
            Clients = clients.ToDictionary(client => client.LegacyId!.Value),
            OrdersAsync = async (legacyIds, token) => await WmsImportLookups.OrderTargetsAsync(orderContext, tenantId, legacyIds, token),
            TasksAsync = async (legacyIds, token) => await WmsImportLookups.TaskTargetsAsync(orderContext, tenantId, legacyIds, token),
            PositionsAsync = async (legacyIds, token) => await WmsImportLookups.PositionIdsAsync(orderContext, tenantId, legacyIds, token),
            Items = (await WmsImportLookups.TrackedByLegacyIdAsync(
                    warehouse.Set<WmsItem>().IgnoreQueryFilters().AsNoTracking().Where(item => item.TenantId == tenantId), item => item.LegacyId, "Kundenartikel", cancellationToken))
                .ToDictionary(entry => entry.Key, entry => entry.Value.Id),
            Users = new WmsUserMatcher(await WmsImportLookups.UsersAsync(systemAdmin, cancellationToken)),
            Existing = existing.ToDictionary(order => order.LegacyId!.Value),
            UsedOrders = [.. usedOrders],
            UsedTasks = [.. usedTasks],
            Keys = keys,
            Persist = async (added, token) =>
            {
                // Neue Aufträge hinzufügen; die geänderten vorhandenen sind verfolgt.
                warehouse.AddRange(added);
                foreach (var book in keys.Values)
                {
                    await WmsImportLookups.StageKeysAsync(warehouse, tenantId, book, token);
                }

                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
                foreach (var book in keys.Values)
                {
                    book.Saved();
                }
            },
            LinkAsync = (link, targetId, legacyIds, token) => WmsOrderLinkStore.LinkAsync(warehouse, tenantId, link, targetId, legacyIds, token),
            MonthDossierTemplate = template,
            CreateMissingAsync = steps is null ? null : steps.CreateAsync,

            // Portaldaten (K1): Länder wie die übrigen WMS-Befehle; Portaldaten über (tenant_id, order_id), Aufträge und
            // Etappen über den Primärschlüssel, je 2'000 Schlüssel.
            Portal = new WmsOrderPortalStep
            {
                AddressPath = addressPath,
                Countries = await OrderImportLookups.CountriesAsync(services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken),
                ExistingAsync = (orderIds, token) => WmsOrderPortalStore.ExistingAsync(warehouse, tenantId, orderIds, token),
                OrderNumbersAsync = (orderIds, token) => WmsOrderPortalStore.OrderNumbersAsync(orderContext, tenantId, orderIds, token),
                TasksAsync = (taskIds, token) => WmsOrderPortalStore.TasksAsync(orderContext, tenantId, taskIds, token),
            },
        };

        await flow.RunAsync(orderPath, taskPath, detailPath, File.Exists(serialPath) ? serialPath : null, File.Exists(journalPath) ? journalPath : null, cancellationToken);
        return report;
    }
}

/// <summary>Was <c>wms-orders</c> nach der Übernahme verknüpft (Entwurf 7.3, <c>intOrderDID</c> des WMS).</summary>
internal enum WmsOrderLink
{
    /// <summary><c>serial_numbers.order_line_id</c>: Kundenartikel-Zeile.</summary>
    SerialLine,

    /// <summary><c>serial_numbers.order_position_id</c>: ERP-Position über <c>intReferenceOrderDID</c>.</summary>
    SerialPosition,

    /// <summary><c>serial_number_journal.order_line_id</c>.</summary>
    JournalLine,

    /// <summary><c>serial_number_journal.order_position_id</c>.</summary>
    JournalPosition,
}

/// <summary>Setzt die Verweise der WMS-Seriennummern und ihres Journals (je 2'000 alte Schlüssel, Index (tenant_id, origin, legacy_id)).</summary>
internal static class WmsOrderLinkStore
{
    public static async Task<int> LinkAsync(WarehouseDbContext warehouse, Guid tenantId, WmsOrderLink link, Guid targetId, IReadOnlyList<int> legacyIds, CancellationToken cancellationToken)
    {
        Guid? target = targetId;
        var total = 0;
        foreach (var block in legacyIds.Distinct().Chunk(WmsImportLookups.KeyBlock))
        {
            var serials = warehouse.Set<SerialNumber>().IgnoreQueryFilters()
                .Where(serial => serial.TenantId == tenantId && serial.Origin == DataOrigin.Wms && serial.LegacyId != null && block.Contains(serial.LegacyId.Value));
            var journal = warehouse.Set<SerialJournalEntry>().IgnoreQueryFilters()
                .Where(entry => entry.TenantId == tenantId && entry.Origin == DataOrigin.Wms && entry.LegacyId != null && block.Contains(entry.LegacyId.Value));
            total += link switch
            {
                WmsOrderLink.SerialLine => await serials.Where(serial => serial.OrderLineId != target)
                    .ExecuteUpdateAsync(update => update.SetProperty(serial => serial.OrderLineId, target), cancellationToken),
                WmsOrderLink.SerialPosition => await serials.Where(serial => serial.OrderPositionId != target)
                    .ExecuteUpdateAsync(update => update.SetProperty(serial => serial.OrderPositionId, target), cancellationToken),
                WmsOrderLink.JournalLine => await journal.Where(entry => entry.OrderLineId != target)
                    .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.OrderLineId, target), cancellationToken),
                _ => await journal.Where(entry => entry.OrderPositionId != target)
                    .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.OrderPositionId, target), cancellationToken),
            };
        }

        return total;
    }
}

/// <summary>Ablauf von <c>wms-orders</c> ohne Datenbank.</summary>
internal sealed class WmsOrderImportFlow
{
    public const string OrderMissing = "WMS-Auftrag ohne übernommenen ERP-Auftrag (intReferenceOrderID); nicht übernommen";

    /// <summary>Ohne ERP-Gegenstück (<c>intReferenceOrderID = 0</c>): entsteht nur mit <c>--create-missing</c> (Entwurf 7.3).</summary>
    public const string WithoutCounterpart = "WMS-Auftrag ohne ERP-Gegenstück (intReferenceOrderID = 0); nur mit --create-missing übernommen";

    public const string CreateUnavailable = "--create-missing: die Anlage über CreateWarehouseOrder ist in diesem Werkzeug nicht verfügbar; nicht übernommen";

    public const string CreatedCount = "ERP-Aufträge angelegt (--create-missing)";

    public const string CreatedEarlierCount = "ERP-Aufträge schon früher angelegt (--create-missing, gleiche RequestId)";

    public const string WouldCreateCount = "ERP-Aufträge würden angelegt (--create-missing, Probelauf)";

    public const string DossierCreatedCount = "Monatsdossiers angelegt (--create-missing)";

    public const string DossierMonthsCount = "Monate der Monatsdossiers je Kunde (--create-missing; ein offenes Monatsdossier wird verwendet)";

    public const string ClientMissing = "Lagerkunde nicht übernommen; WMS-Auftrag nicht übernommen";

    public const string TaskMissing = "WMS-Etappe ohne übernommene ERP-Etappe desselben Auftrags (intReferenceOrderTaskID); nicht übernommen (ein späterer Lauf versucht es wieder)";

    public const string OrderShared = "ERP-Auftrag gehört schon zu einem anderen WMS-Auftrag (ein WMS-Teil je Auftrag); nicht übernommen";

    public const string TaskShared = "ERP-Etappe gehört schon zu einer anderen WMS-Etappe; nicht übernommen";

    public const string ItemMissing = "Kundenartikel nicht übernommen; Zeile nicht übernommen";

    public const string LineRejected = "Zeile von der Regel abgelehnt; nur diese Zeile nicht übernommen";

    public const string LockUserMissing = "Etappe in Bearbeitung (intStatusTransfer = Personal-Nr.), aber kein Helios-Benutzer mit dieser Personal-Nr.; Stand 21 als 15 übernommen";

    public const string MixedState = "Stand der Richtung im Altsystem gemischt (abgeschlossen und schon übernommene offene Zeilen); diese abgeschlossene Zeile bleibt offen (von Hand prüfen)";

    public const string StateReopened = "Zeile in Helios abgeschlossen, im Altsystem wieder offen; Stand nicht zurückgesetzt (von Hand prüfen)";

    public const string ChangedInHelios = "Lagerauftrag in Helios seit der Übernahme geändert; nicht nachgeführt";

    public required OrderImportRun Run { get; init; }

    public required WmsImportOptions Options { get; init; }

    public required IReadOnlyDictionary<int, WmsClient> Clients { get; init; }

    /// <summary>ERP-Aufträge nach altem Schlüssel, nur die im Export genannten (je Block).</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, OrderTarget>>> OrdersAsync { get; init; }

    /// <summary>ERP-Etappen nach altem Schlüssel, nur die im Export genannten (je Block).</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, OrderTaskTarget>>> TasksAsync { get; init; }

    /// <summary>ERP-Positionen nach altem Schlüssel, nur die im Export genannten (je Block).</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, Guid>>> PositionsAsync { get; init; }

    public required IReadOnlyDictionary<int, WmsItemId> Items { get; init; }

    public required WmsUserMatcher Users { get; init; }

    /// <summary>Übernommene Lageraufträge nach altem Schlüssel (verfolgt, mit Etappen und Zeilen).</summary>
    public required Dictionary<int, WmsOrder> Existing { get; init; }

    /// <summary>Helios-Aufträge und -Etappen mit WMS-Teil (eindeutig: (tenant_id, order_id) bzw. (tenant_id, task_id)).</summary>
    public required HashSet<Guid> UsedOrders { get; init; }

    public required HashSet<Guid> UsedTasks { get; init; }

    public required IReadOnlyDictionary<string, WmsKeyBook> Keys { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Setzt einen Verweis bei den genannten alten Schlüsseln; liefert die Zahl der geänderten Zeilen.</summary>
    public required Func<WmsOrderLink, Guid, IReadOnlyList<int>, CancellationToken, Task<int>> LinkAsync { get; init; }

    /// <summary>
    /// Legt einen fehlenden ERP-Auftrag an (Monatsdossier, Auftrag mit Etappe 1, Verknüpfung; <see cref="WmsOrderCreateSteps"/>);
    /// <c>null</c> = nicht verfügbar. Im Probelauf nie aufgerufen.
    /// </summary>
    public Func<WmsOrderCreatePlan, CancellationToken, Task<WmsOrderCreateOutcome>>? CreateMissingAsync { get; init; }

    /// <summary>Vorlage für Name1 des Monatsdossiers (<c>{0}</c> Monat, <c>{1}</c> Jahr; WR-55).</summary>
    public string MonthDossierTemplate { get; init; } = WmsOrderCreatePlanner.Template(null);

    /// <summary>Portaldaten der übernommenen Lageraufträge (K1); <c>null</c> = ohne Portaldaten.</summary>
    public WmsOrderPortalStep? Portal { get; init; }

    public List<WmsOrder> Created { get; } = [];

    /// <summary>Was <c>--create-missing</c> geplant hat (auch im Probelauf), nach <c>intOrderID</c>.</summary>
    public Dictionary<int, WmsOrderCreatePlan> Planned { get; } = [];

    private readonly HashSet<(Guid Customer, int Year, int Month)> _months = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string orderPath, string taskPath, string detailPath, string? serialPath, string? journalPath, CancellationToken cancellationToken)
    {
        var orders = await WmsImportSource.ReadAllAsync(orderPath, WmsOrderRow.Parse, WmsImportSource.WmsDatabase, false, cancellationToken);
        var taskRows = await WmsImportSource.ReadAllAsync(taskPath, WmsTaskRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var details = await WmsImportSource.ReadAllAsync(detailPath, WmsOrderDetailRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        if (Portal is not null)
        {
            await Portal.LoadAsync(Run, cancellationToken);
        }

        // Nur die im Export genannten ERP-Schlüssel nachschlagen, je Block über (tenant_id, legacy_id).
        var orderTargets = await OrdersAsync([.. orders.Select(row => row.ReferenceOrderId).Where(id => id > 0).Distinct()], cancellationToken);
        var taskTargets = await TasksAsync([.. taskRows.Select(row => row.ReferenceTaskId).Where(id => id > 0).Distinct()], cancellationToken);
        var positions = await PositionsAsync([.. details.Select(detail => detail.ReferenceLineId).Where(id => id > 0).Distinct()], cancellationToken);
        MapPositions(details, positions);

        var tasks = taskRows.ToLookup(task => task.OrderId);
        var byTask = details.Where(detail => !detail.IsDeleted).ToLookup(detail => detail.TaskId);
        var added = new List<object>();
        foreach (var row in orders)
        {
            await ImportOrderAsync(row, [.. tasks[row.Id]], byTask, orderTargets, taskTargets, added, cancellationToken);
        }

        if (Portal is not null)
        {
            await Portal.RunAsync(Run, added, cancellationToken);
        }

        // Zeilen aller Lageraufträge mit altem Schlüssel (auch früherer Läufe), für die Verknüpfung.
        var lines = new Dictionary<int, Guid>();
        foreach (var line in Existing.Values.Concat(Created).SelectMany(order => order.Lines).Where(line => line.LegacyId is not null))
        {
            lines.TryAdd(line.LegacyId!.Value, line.Id.Value);
        }

        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
            await LinkSerialsAsync(serialPath, journalPath, lines, cancellationToken);
        }
    }

    /// <summary>Zuordnung «position»: jede WMS-Position mit ERP-Gegenstück (<c>intReferenceOrderDID</c>), auch ohne Lagerauftrag.</summary>
    private void MapPositions(List<WmsOrderDetailRow> details, IReadOnlyDictionary<int, Guid> positions)
    {
        foreach (var detail in details.Where(detail => !detail.IsDeleted && detail.ReferenceLineId > 0 && Run.BelongsToCompany(detail)))
        {
            if (positions.TryGetValue(detail.ReferenceLineId, out var position))
            {
                Keys[WmsLegacyEntities.Position].Set(detail.Id, position);
            }
            else
            {
                Report.Count("WMS-Positionen mit ERP-Verweis, deren ERP-Position nicht übernommen ist");
            }
        }
    }

    private async Task ImportOrderAsync(
        WmsOrderRow row,
        List<WmsTaskRow> tasks,
        ILookup<int, WmsOrderDetailRow> details,
        IReadOnlyDictionary<int, OrderTarget> orderTargets,
        IReadOnlyDictionary<int, OrderTaskTarget> taskTargets,
        List<object> added,
        CancellationToken cancellationToken)
    {
        Report.SourceRows++;
        if (!Run.BelongsToCompany(row) || row.IsDeleted)
        {
            Report.SkippedDeleted++;
            return;
        }

        if (Existing.TryGetValue(row.Id, out var present))
        {
            Resync(row, present, tasks, details, taskTargets);
            Portal?.Note(row, present, tasks);
            return;
        }

        if (!Clients.TryGetValue(row.ClientId, out var client))
        {
            Run.Findings.Add(ClientMissing, WmsOrderRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }

        Guid orderId;
        Guid? createdTask = null;
        Guid? requestId = null;
        if (orderTargets.TryGetValue(row.ReferenceOrderId, out var order))
        {
            orderId = order.Id;
        }
        else if (row.ReferenceOrderId > 0 || !Options.CreateMissing)
        {
            // Mit ERP-Verweis entsteht der Auftrag über «orders», nie ein zweites Mal hier.
            Run.Findings.Add(row.ReferenceOrderId > 0 ? OrderMissing : WithoutCounterpart, WmsOrderRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }
        else if (await CreateMissingOrderAsync(row, tasks, client, cancellationToken) is { } created)
        {
            (orderId, createdTask, requestId) = created;
        }
        else
        {
            Report.NotImported++;
            return;
        }

        if (UsedOrders.Contains(orderId))
        {
            Run.Findings.Add(OrderShared, WmsOrderRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }

        WmsOrder wmsOrder;
        try
        {
            var branch = client.Branches.FirstOrDefault(entry => entry.LegacyId == row.ClientBranchId)?.Id;
            wmsOrder = WmsOrder.Create(WmsOrderId.New(), orderId, client.Id, branch, WmsOrderSource.Migration, requestId, null, row.OrderUserId > 0 ? row.OrderUserId : null, row.Id);
            Run.Stamp(wmsOrder, row.Stamp);
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", WmsOrderRow.IdColumn, row.Id);
            Report.Failed++;
            return;
        }

        // Etappen und Zeilen lehnen nur sich selbst ab; der Auftrag gilt erst danach als vergeben.
        SyncTasks(wmsOrder, tasks, details, taskTargets, createdTask, isNew: true);
        UsedOrders.Add(orderId);
        Keys[WmsLegacyEntities.Order].Set(row.Id, orderId);
        Created.Add(wmsOrder);
        added.Add(wmsOrder);
        Portal?.Note(row, wmsOrder, tasks, provisional: Run.DryRun && requestId is not null);
        Report.Imported++;
    }

    /// <summary>
    /// <c>--create-missing</c> (Entwurf 7.3, WR-55/56): plant den ERP-Auftrag aus der WMS-Zeile und legt ihn an (ohne
    /// <c>--dry-run</c>). Im Probelauf stehen vorläufige Schlüssel für Auftrag und Etappe, damit Etappen und Zeilen gezählt
    /// werden; gespeichert wird nichts.
    /// </summary>
    /// <returns>Auftrag, Etappe 1 und RequestId; <c>null</c>, wenn nichts entsteht (mit Befund).</returns>
    private async Task<(Guid OrderId, Guid? TaskId, Guid? RequestId)?> CreateMissingOrderAsync(
        WmsOrderRow row,
        List<WmsTaskRow> tasks,
        WmsClient client,
        CancellationToken cancellationToken)
    {
        var (plan, problem) = WmsOrderCreatePlanner.Plan(row, tasks, client, MonthDossierTemplate, Run);
        if (plan is null)
        {
            Run.Findings.Add(problem!, WmsOrderRow.IdColumn, row.Id);
            return null;
        }

        Planned[row.Id] = plan;
        if (_months.Add((plan.Dossier.CustomerId, plan.Dossier.Year, plan.Dossier.Month)))
        {
            Report.Count(DossierMonthsCount);
        }

        if (Run.DryRun)
        {
            Report.Count(WouldCreateCount);
            return (plan.RequestId, Guid.CreateVersion7(), plan.RequestId);
        }

        if (CreateMissingAsync is null)
        {
            Run.Findings.Add(CreateUnavailable, WmsOrderRow.IdColumn, row.Id);
            return null;
        }

        var outcome = await CreateMissingAsync(plan, cancellationToken);
        if (outcome.Problem is { } rejected)
        {
            Run.Findings.Add(rejected, WmsOrderRow.IdColumn, row.Id);
            return null;
        }

        Report.Count(outcome.OrderCreated ? CreatedCount : CreatedEarlierCount);
        if (outcome.DossierCreated)
        {
            Report.Count(DossierCreatedCount);
        }

        return (outcome.OrderId, outcome.TaskId, plan.RequestId);
    }

    /// <summary>
    /// Führt einen schon übernommenen Lagerauftrag nach (Stichtag, Entwurf 7.4): fehlende Etappen und Zeilen über den alten
    /// Schlüssel, Stand, gelieferte Mengen und Sperre. Ein in Helios geänderter Auftrag bleibt, wie er ist.
    /// </summary>
    private void Resync(WmsOrderRow row, WmsOrder order, List<WmsTaskRow> tasks, ILookup<int, WmsOrderDetailRow> details, IReadOnlyDictionary<int, OrderTaskTarget> taskTargets)
    {
        if (!OrderImportRun.IsUntouchedSinceImport(order, row.Stamp))
        {
            Run.Findings.Add(ChangedInHelios, WmsOrderRow.IdColumn, row.Id);
            Report.NotUpdatedChanged++;
            return;
        }

        var revision = order.Revision;
        SyncTasks(order, tasks, details, taskTargets, null, isNew: false);
        if (order.Revision != revision)
        {
            Report.Updated++;
        }
        else
        {
            Report.Unchanged++;
        }
    }

    private void SyncTasks(
        WmsOrder order,
        List<WmsTaskRow> tasks,
        ILookup<int, WmsOrderDetailRow> details,
        IReadOnlyDictionary<int, OrderTaskTarget> taskTargets,
        Guid? createdTask,
        bool isNew)
    {
        foreach (var task in tasks.Where(task => !task.IsDeleted).OrderBy(task => task.Id))
        {
            Guid helios;
            if (order.Tasks.FirstOrDefault(entry => entry.LegacyId == task.Id) is { } present)
            {
                helios = present.TaskId;
            }
            else
            {
                var taskId = taskTargets.TryGetValue(task.ReferenceTaskId, out var target) && target.OrderId == order.OrderId ? target.Id : createdTask;
                if (taskId is not { } candidate)
                {
                    Run.Findings.Add(TaskMissing, WmsTaskRow.IdColumn, task.Id);
                    continue;
                }

                createdTask = null;
                if (UsedTasks.Contains(candidate))
                {
                    Run.Findings.Add(TaskShared, WmsTaskRow.IdColumn, task.Id);
                    continue;
                }

                try
                {
                    Run.Stamp(order.AddTask(candidate, task.Id), task.Stamp);
                }
                catch (BusinessRuleViolationException exception)
                {
                    Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); Etappe nicht übernommen", WmsTaskRow.IdColumn, task.Id);
                    continue;
                }

                UsedTasks.Add(candidate);
                Keys[WmsLegacyEntities.Task].Set(task.Id, candidate);
                helios = candidate;
                if (!isNew)
                {
                    Report.Count("Etappen nachgeholt (Lagerauftrag schon übernommen)");
                }
            }

            SyncLines(order, helios, task, [.. details[task.Id].OrderBy(detail => detail.Id)]);
        }
    }

    /// <summary>
    /// Kundenartikel-Zeilen (Gruppenart 1, <c>intReferenceOrderDID = 0</c>; Entwurf 7.3): fehlende ergänzen, zuerst die
    /// abgeschlossenen je Richtung, dann die übrigen; gelieferte Mengen nachführen; eine Richtung abschliessen, wenn das
    /// Altsystem sie abgeschlossen hat (das Original setzt den Stand je Etappe und Richtung,
    /// <c>usp_WMS_SD_ORDE_SaveOrderStatus.sql:50-60</c>); Stand 21 nur mit Sperre des Benutzers aus
    /// <c>intStatusTransfer</c> (Personal-Nr.); eine Sperre ohne Zeile in Bearbeitung im Altsystem wird aufgehoben.
    /// </summary>
    private void SyncLines(WmsOrder order, Guid taskId, WmsTaskRow task, List<WmsOrderDetailRow> details)
    {
        var own = new List<WmsOrderDetailRow>();
        foreach (var detail in details)
        {
            if (detail.ReferenceLineId > 0)
            {
                Report.Count("übrige Positionen (mit den ERP-Aufträgen übernommen)");
            }
            else if (detail.GroupType != WmsLegacyValues.ClientItemGroupType)
            {
                Report.Count("Positionen ohne Gegenstück, die keine Kundenartikel sind");
            }
            else if (!Items.ContainsKey(detail.ItemId))
            {
                Run.Findings.Add(ItemMissing, WmsOrderDetailRow.IdColumn, detail.Id);
            }
            else
            {
                own.Add(detail);
            }
        }

        var present = new Dictionary<int, WmsOrderLine>();
        foreach (var line in order.Lines.Where(line => line.TaskId == taskId && line.LegacyId is not null))
        {
            present.TryAdd(line.LegacyId!.Value, line);
        }

        static WmsDirection? DirectionOf(WmsOrderDetailRow detail) => WmsLineTypes.DirectionOf(detail.LineType);
        static bool IsCompleted(WmsOrderDetailRow detail) => WmsLegacyValues.ProcessingState(detail.Status) == WmsProcessingState.Completed;

        var completed = own.Where(detail => IsCompleted(detail) && DirectionOf(detail) is not null).ToList();
        foreach (var detail in completed.Where(detail => !present.ContainsKey(detail.Id)))
        {
            TryAdd(order, taskId, detail);
        }

        var lines = new Dictionary<int, WmsOrderLine>();
        foreach (var line in order.Lines.Where(line => line.TaskId == taskId && line.LegacyId is not null))
        {
            lines.TryAdd(line.LegacyId!.Value, line);
        }

        var inProgress = own.FirstOrDefault(detail => WmsLegacyValues.ProcessingState(detail.Status) == WmsProcessingState.InProgress && DirectionOf(detail) is not null);
        var wmsTask = order.GetTask(taskId);
        if (inProgress is null && wmsTask.LockedByUserId is { } holder && wmsTask.LockedDirection is { } locked)
        {
            order.Release(taskId, holder, locked, isAdministrator: true);
            Report.Count("Sperren aufgehoben (im Altsystem nicht mehr in Bearbeitung)");
        }

        foreach (var direction in completed.Select(detail => DirectionOf(detail)!.Value).Distinct())
        {
            // Schon übernommene, im Altsystem noch offene Zeilen derselben Richtung würde der Abschluss mitnehmen.
            var stillOpen = own.Where(detail => DirectionOf(detail) == direction && !IsCompleted(detail) && present.ContainsKey(detail.Id)).ToList();
            if (stillOpen.Count > 0)
            {
                completed.Where(detail => DirectionOf(detail) == direction && lines.TryGetValue(detail.Id, out var line) && line.ProcessingState != WmsProcessingState.Completed)
                    .ToList().ForEach(detail => Run.Findings.Add(MixedState, WmsOrderDetailRow.IdColumn, detail.Id));
                continue;
            }

            if (order.LinesOf(taskId, direction).Any(line => line.ProcessingState != WmsProcessingState.Completed))
            {
                order.CompleteDirection(taskId, direction);
            }
        }

        foreach (var detail in own.Where(detail => !present.ContainsKey(detail.Id) && !completed.Contains(detail)))
        {
            TryAdd(order, taskId, detail);
            if (DirectionOf(detail) is null && detail.Status >= 21)
            {
                Report.Count("Zeilen ohne Lagerbewegung: Stand nicht übernommen (offen)");
            }
        }

        foreach (var detail in own.Where(detail => present.ContainsKey(detail.Id)))
        {
            var line = present[detail.Id];
            if (line.ProcessingState == WmsProcessingState.Completed && !IsCompleted(detail) && DirectionOf(detail) is not null)
            {
                Run.Findings.Add(StateReopened, WmsOrderDetailRow.IdColumn, detail.Id);
            }

            var delivered = Math.Max(0m, detail.DeliveredQuantity);
            if (line.DeliveredQuantity != delivered)
            {
                try
                {
                    order.SetDeliveredQuantity(line.Id, delivered);
                    Report.Count("gelieferte Mengen nachgeführt");
                }
                catch (BusinessRuleViolationException exception)
                {
                    Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); gelieferte Menge nicht nachgeführt", WmsOrderDetailRow.IdColumn, detail.Id);
                }
            }
        }

        foreach (var line in present.Values.Where(line => own.TrueForAll(detail => detail.Id != line.LegacyId)))
        {
            Report.Count("Zeilen im Altsystem gelöscht oder kein Kundenartikel mehr; in Helios belassen (von Hand prüfen)");
        }

        if (inProgress is not null && order.GetTask(taskId).LockedByUserId is null)
        {
            Lock(order, taskId, task, DirectionOf(inProgress)!.Value);
        }
    }

    private void Lock(WmsOrder order, Guid taskId, WmsTaskRow task, WmsDirection direction)
    {
        if (task.StatusTransfer == 0 || Users.Match(task.StatusTransfer, null) is not { } user)
        {
            Run.Findings.Add(LockUserMissing, WmsTaskRow.IdColumn, task.Id);
            return;
        }

        try
        {
            order.Lock(taskId, user.Id, direction, Run.Now, isAdministrator: true);
            Report.Count("Etappen in Bearbeitung mit Sperre übernommen (offene Zwischenstände vor dem Stichtag abschliessen)");
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); Sperre nicht übernommen", WmsTaskRow.IdColumn, task.Id);
        }
    }

    /// <summary>Legt eine Zeile an; lehnt eine Regel sie ab, fehlt nur diese Zeile (der Auftrag bleibt).</summary>
    private void TryAdd(WmsOrder order, Guid taskId, WmsOrderDetailRow detail)
    {
        WmsOrderLine? line = null;
        try
        {
            line = order.AddLine(
                taskId,
                new WmsLineInput(Items[detail.ItemId], Math.Max(0m, detail.Quantity), detail.LineType, detail.Room?.Trim() ?? string.Empty, Math.Max(0m, detail.Price), detail.HasDuration ? Math.Max(0m, detail.Duration) : null),
                legacyId: detail.Id);
            Run.Stamp(line, detail.Stamp);
            if (detail.DeliveredQuantity > 0)
            {
                order.SetDeliveredQuantity(line.Id, detail.DeliveredQuantity);
            }

            Report.Count("Kundenartikel-Zeilen übernommen");
        }
        catch (BusinessRuleViolationException exception)
        {
            if (line is not null)
            {
                order.RemoveLine(line.Id);
            }

            Run.Findings.Add($"{LineRejected} ({exception.Rule})", WmsOrderDetailRow.IdColumn, detail.Id);
            Report.Count("Kundenartikel-Zeilen abgelehnt");
        }
    }

    /// <summary>
    /// Verknüpft Seriennummern und Seriennummer-Journal des WMS über <c>intOrderDID</c> (Entwurf 7.3): mit der eigenen
    /// Kundenartikel-Zeile, sonst über die Zuordnung «position» mit der ERP-Position. Alle Zeilen mit altem Schlüssel
    /// zählen, auch die früherer Läufe; wiederholbar (nur abweichende Verweise werden gesetzt).
    /// </summary>
    private async Task LinkSerialsAsync(string? serialPath, string? journalPath, Dictionary<int, Guid> lines, CancellationToken cancellationToken)
    {
        var positions = Keys[WmsLegacyEntities.Position].Current;
        if (serialPath is not null)
        {
            var serials = await WmsImportSource.ReadAllAsync(serialPath, WmsSerialRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
            var targets = Targets(serials.Where(serial => !serial.IsDeleted).Select(serial => (serial.Id, serial.OrderLineId)), lines, positions, "Seriennummern");
            await LinkAllAsync(targets, WmsOrderLink.SerialLine, WmsOrderLink.SerialPosition, "Seriennummern", cancellationToken);
        }

        if (journalPath is not null)
        {
            var references = new List<(int Id, int OrderLineId)>();
            await foreach (var block in WmsImportSource.ReadBlocksAsync(journalPath, WmsSerialJournalRow.Parse, WmsImportSource.WmsDatabase, SerialImportFlow.BlockSize, null, cancellationToken))
            {
                references.AddRange(block.Where(row => !row.IsDeleted && row.OrderLineId > 0).Select(row => (row.Id, row.OrderLineId)));
            }

            var targets = Targets(references, lines, positions, "Journalzeilen");
            await LinkAllAsync(targets, WmsOrderLink.JournalLine, WmsOrderLink.JournalPosition, "Journalzeilen", cancellationToken);
        }
    }

    private Dictionary<(bool IsLine, Guid Target), List<int>> Targets(
        IEnumerable<(int Id, int OrderLineId)> rows,
        IReadOnlyDictionary<int, Guid> lines,
        IReadOnlyDictionary<int, Guid> positions,
        string what)
    {
        var targets = new Dictionary<(bool IsLine, Guid Target), List<int>>();
        foreach (var (id, orderLineId) in rows.Where(row => row.OrderLineId > 0))
        {
            (bool IsLine, Guid Target) target;
            if (lines.TryGetValue(orderLineId, out var line))
            {
                target = (true, line);
            }
            else if (positions.TryGetValue(orderLineId, out var position))
            {
                target = (false, position);
            }
            else
            {
                Report.Count($"{what} mit intOrderDID ohne Kundenartikel-Zeile und ohne ERP-Position");
                continue;
            }

            if (!targets.TryGetValue(target, out var ids))
            {
                ids = [];
                targets[target] = ids;
            }

            ids.Add(id);
        }

        return targets;
    }

    private async Task LinkAllAsync(Dictionary<(bool IsLine, Guid Target), List<int>> targets, WmsOrderLink line, WmsOrderLink position, string what, CancellationToken cancellationToken)
    {
        foreach (var ((isLine, target), ids) in targets)
        {
            var updated = await LinkAsync(isLine ? line : position, target, ids, cancellationToken);
            Report.Count(isLine ? $"{what} mit Kundenartikel-Zeile verknüpft" : $"{what} mit ERP-Position verknüpft (intReferenceOrderDID)", updated);
        }
    }
}
