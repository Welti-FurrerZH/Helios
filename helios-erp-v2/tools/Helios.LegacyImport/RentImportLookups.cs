using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Nachschlagetabellen der Übernahme des Mietkontos (Paket MU). Artikel liegen als Ganzes im Speicher
// (Muster OrderImportLookups.ItemsAsync); Aufträge, Etappen, Positionen und Dossiers werden je Block über
// den alten Schlüssel bzw. die Id nachgeschlagen (Index (tenant_id, legacy_id) bzw. Primärschlüssel).

/// <summary>Ein Artikel des Nachbaus mit der Momentaufnahme fürs Mietkonto.</summary>
/// <param name="Id">Id des Artikels.</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe (Typgruppe 1078); <c>null</c>, wenn der Artikel keine Gruppe hat.</param>
/// <param name="IsWarehouseRent">«Lagermiete» der Gruppe.</param>
/// <param name="HasSerialNumbers">«mit Serien-Nr.» des Artikels.</param>
internal sealed record RentImportItem(Guid Id, int? GroupTypeNumber, bool IsWarehouseRent, bool HasSerialNumbers);

/// <summary>Ein übernommener Auftrag mit den Angaben für die Anzeigekopien.</summary>
internal sealed record RentImportOrder(
    Guid Id,
    int Number,
    DateOnly OrderDate,
    Guid? DossierId,
    Guid DepartmentId,
    Guid? BranchId,
    bool IsDeleted);

/// <summary>Eine übernommene Etappe.</summary>
internal sealed record RentImportTask(Guid Id, Guid OrderId, int Number, Guid? SchedulingDepartmentId, bool IsDeleted);

/// <summary>Eine bereits übernommene Position: was ein weiterer Lauf an «fakturiert bis» nachführt.</summary>
/// <param name="Id">Id der Position.</param>
/// <param name="LegacyBilledThrough">Heutiges «fakturiert bis» aus dem Altsystem.</param>
/// <param name="IsWarehouseRent">«Lagermiete» der Momentaufnahme (Raster, R-33).</param>
/// <param name="IsDeleted">Im neuen System gelöscht: Die Übernahme lässt sie unberührt.</param>
internal sealed record RentImportExistingLine(Guid Id, DateOnly? LegacyBilledThrough, bool IsWarehouseRent, bool IsDeleted)
{
    /// <summary>Raster der Position: Lagermiete in Monaten, sonst Halbmonate.</summary>
    public RentGridKind Grid => IsWarehouseRent ? RentGridKind.Month : RentGridKind.HalfMonth;
}

/// <summary>Eine bereits übernommene Position, wie <see cref="RentImportLookups.ExistingLinesQuery"/> sie liest.</summary>
internal sealed record RentImportExistingLineRow(
    int LegacyId,
    RentAccountLineId Id,
    DateOnly? LegacyBilledThrough,
    bool IsWarehouseRent,
    bool IsDeleted);

/// <summary>Was ein Block von Positionen nachschlägt.</summary>
/// <param name="Orders">Alter Schlüssel des Auftrags → Auftrag.</param>
/// <param name="Tasks">Alter Schlüssel der Etappe → Etappe.</param>
/// <param name="FirstTasks">Id des Auftrags → erste nicht gelöschte Etappe (Ersatz, wenn die Etappe fehlt).</param>
/// <param name="Positions">Alter Schlüssel der Auftragsposition → Id und gelöscht.</param>
/// <param name="DossierNumbers">Id des Dossiers → Nummer.</param>
/// <param name="ExistingLines">Bereits übernommene Positionen nach altem Schlüssel.</param>
internal sealed record RentLineBlockLookups(
    IReadOnlyDictionary<int, RentImportOrder> Orders,
    IReadOnlyDictionary<int, RentImportTask> Tasks,
    IReadOnlyDictionary<Guid, RentImportTask> FirstTasks,
    IReadOnlyDictionary<int, OrderTarget> Positions,
    IReadOnlyDictionary<Guid, long?> DossierNumbers,
    IReadOnlyDictionary<int, RentImportExistingLine> ExistingLines);

/// <summary>Neues «fakturiert bis» einer bereits übernommenen Position.</summary>
/// <param name="LineId">Id der Position.</param>
/// <param name="LegacyBilledThrough">Neuer Wert (auch leer).</param>
internal readonly record struct RentBilledThroughChange(Guid LineId, DateOnly? LegacyBilledThrough);

/// <summary>Die Konten im neuen System vor dem Lauf.</summary>
/// <param name="ByLegacyId">Bereits übernommene Konten (auch gelöschte): alter Schlüssel → Id.</param>
/// <param name="DeletedLegacyIds">Alte Schlüssel übernommener, im neuen System gelöschter Konten.</param>
/// <param name="ByCustomerKind">Nicht gelöschte Konten je Kunde und Art.</param>
internal sealed record RentExistingAccounts(
    IReadOnlyDictionary<int, RentAccountId> ByLegacyId,
    IReadOnlySet<int> DeletedLegacyIds,
    IReadOnlyDictionary<(Guid CustomerId, RentAccountKind Kind), RentAccountId> ByCustomerKind);

internal static class RentImportLookups
{
    /// <summary>So viele Positionen ändert eine Anweisung von <see cref="UpdateBilledThroughInChunksAsync"/> höchstens.</summary>
    public const int UpdateChunkSize = 1000;

    /// <summary>Momentaufnahme je Artikel aus dem Artikelstamm des Nachbaus (auch gelöschte Artikel).</summary>
    public static async Task<IReadOnlyDictionary<int, RentImportItem>> ItemsAsync(ItemDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var groups = (await context.Set<ItemGroup>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(group => group.TenantId == tenantId)
                .Select(group => new { group.Id, group.TypeNumber, group.IsWarehouseRent })
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.Id);

        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .Select(item => new { item.Id, LegacyId = item.LegacyId!.Value, item.GroupId, item.HasSerialNumbers })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, RentImportItem>(items.Count);
        foreach (var item in items)
        {
            var group = item.GroupId is { } groupId && groups.TryGetValue(groupId, out var found) ? found : null;
            map.TryAdd(item.LegacyId, new RentImportItem(
                item.Id.Value,
                group is null ? null : Math.Max(0, group.TypeNumber),
                group?.IsWarehouseRent ?? false,
                item.HasSerialNumbers));
        }

        return map;
    }

    /// <summary>Die Konten des Mandanten im neuen System (rund 16'000, nur drei Spalten).</summary>
    public static async Task<RentExistingAccounts> AccountsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var accounts = await context.Set<RentAccount>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(account => account.TenantId == tenantId)
            .Select(account => new { account.Id, account.LegacyId, account.CustomerId, account.Kind, account.IsDeleted })
            .ToListAsync(cancellationToken);

        var byLegacyId = new Dictionary<int, RentAccountId>();
        var deleted = new HashSet<int>();
        var byCustomerKind = new Dictionary<(Guid, RentAccountKind), RentAccountId>();
        foreach (var account in accounts.OrderBy(account => account.LegacyId ?? int.MaxValue))
        {
            if (account.LegacyId is { } legacyId)
            {
                byLegacyId.TryAdd(legacyId, account.Id);
                if (account.IsDeleted)
                {
                    deleted.Add(legacyId);
                }
            }

            if (!account.IsDeleted)
            {
                byCustomerKind.TryAdd((account.CustomerId, account.Kind), account.Id);
            }
        }

        return new RentExistingAccounts(byLegacyId, deleted, byCustomerKind);
    }

    /// <summary>Alte Schlüssel → Id aller übernommenen Positionen des Mandanten (auch gelöschter; rund 75'000, zwei Spalten).</summary>
    public static async Task<Dictionary<int, Guid>> LineIdsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var lines = await context.Set<RentAccountLine>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(line => line.TenantId == tenantId && line.LegacyId != null)
            .Select(line => new { line.Id, LegacyId = line.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, Guid>(lines.Count);
        foreach (var line in lines)
        {
            map.TryAdd(line.LegacyId, line.Id.Value);
        }

        return map;
    }

    /// <summary>Was ein Block von Positionen braucht: Aufträge, Etappen, Ersatz-Etappen, Positionen, Dossiers, vorhandene Zeilen.</summary>
    public static async Task<RentLineBlockLookups> LineBlockAsync(
        OrderDbContext orders,
        ProjectDbContext projects,
        WarehouseDbContext warehouse,
        Guid tenantId,
        IReadOnlyList<LegacyRentAccountLineRow> rows,
        CancellationToken cancellationToken)
    {
        var orderMap = await OrdersAsync(orders, tenantId, Keys(rows.Select(row => row.OrderId)), cancellationToken);
        var taskMap = await TasksAsync(orders, tenantId, Keys(rows.Select(row => row.TaskId)), cancellationToken);
        var firstTasks = await FirstTasksAsync(orders, tenantId, orderMap.Values.Select(order => order.Id).Distinct().ToList(), cancellationToken);
        var positions = await PositionsAsync(orders, tenantId, Keys(rows.Select(row => row.PositionId)), cancellationToken);
        var dossiers = await DossierNumbersAsync(
            projects,
            tenantId,
            orderMap.Values.Where(order => order.DossierId is not null).Select(order => order.DossierId!.Value).Distinct().ToList(),
            cancellationToken);
        var existing = await ExistingLinesAsync(warehouse, tenantId, Keys(rows.Select(row => row.Id)), cancellationToken);
        return new RentLineBlockLookups(orderMap, taskMap, firstTasks, positions, dossiers, existing);
    }

    /// <summary>Aufträge nach altem Schlüssel (auch gelöschte).</summary>
    public static async Task<Dictionary<int, RentImportOrder>> OrdersAsync(OrderDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, RentImportOrder>(legacyIds.Count);
        if (legacyIds.Count == 0)
        {
            return map;
        }

        var wanted = legacyIds.ToList();
        var rows = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && order.LegacyId != null && wanted.Contains(order.LegacyId!.Value))
            .Select(order => new
            {
                order.Id,
                LegacyId = order.LegacyId!.Value,
                order.Number,
                order.OrderDate,
                order.DossierId,
                order.DepartmentId,
                order.BranchId,
                order.IsDeleted,
            })
            .ToListAsync(cancellationToken);
        foreach (var order in rows)
        {
            map.TryAdd(order.LegacyId, new RentImportOrder(
                order.Id.Value,
                order.Number,
                order.OrderDate,
                order.DossierId,
                order.DepartmentId,
                order.BranchId,
                order.IsDeleted));
        }

        return map;
    }

    /// <summary>Etappen nach altem Schlüssel (auch gelöschte).</summary>
    public static async Task<Dictionary<int, RentImportTask>> TasksAsync(OrderDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, RentImportTask>(legacyIds.Count);
        if (legacyIds.Count == 0)
        {
            return map;
        }

        var wanted = legacyIds.ToList();
        var rows = await context.Set<OrderTask>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId && task.LegacyId != null && wanted.Contains(task.LegacyId!.Value))
            .Select(task => new { task.Id, LegacyId = task.LegacyId!.Value, task.OrderId, task.Number, task.SchedulingDepartmentId, task.IsDeleted })
            .ToListAsync(cancellationToken);
        foreach (var task in rows)
        {
            map.TryAdd(task.LegacyId, new RentImportTask(task.Id.Value, task.OrderId.Value, task.Number, task.SchedulingDepartmentId, task.IsDeleted));
        }

        return map;
    }

    /// <summary>Je Auftrag die erste nicht gelöschte Etappe (kleinste Nummer).</summary>
    public static async Task<Dictionary<Guid, RentImportTask>> FirstTasksAsync(OrderDbContext context, Guid tenantId, IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, RentImportTask>(orderIds.Count);
        if (orderIds.Count == 0)
        {
            return map;
        }

        var wanted = orderIds.Select(OrderEntryId.From).ToList();
        var rows = await context.Set<OrderTask>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId && !task.IsDeleted && wanted.Contains(task.OrderId))
            .Select(task => new { task.Id, task.OrderId, task.Number, task.SchedulingDepartmentId })
            .ToListAsync(cancellationToken);
        foreach (var task in rows.OrderBy(task => task.Number).ThenBy(task => task.Id.Value))
        {
            map.TryAdd(task.OrderId.Value, new RentImportTask(task.Id.Value, task.OrderId.Value, task.Number, task.SchedulingDepartmentId, IsDeleted: false));
        }

        return map;
    }

    /// <summary>Auftragspositionen nach altem Schlüssel (auch gelöschte).</summary>
    public static async Task<Dictionary<int, OrderTarget>> PositionsAsync(OrderDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, OrderTarget>(legacyIds.Count);
        if (legacyIds.Count == 0)
        {
            return map;
        }

        var wanted = legacyIds.ToList();
        var rows = await context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && position.LegacyId != null && wanted.Contains(position.LegacyId!.Value))
            .Select(position => new { position.Id, LegacyId = position.LegacyId!.Value, position.IsDeleted })
            .ToListAsync(cancellationToken);
        foreach (var position in rows)
        {
            map.TryAdd(position.LegacyId, new OrderTarget(position.Id.Value, position.IsDeleted));
        }

        return map;
    }

    /// <summary>Nummern der Dossiers nach Id (auch gelöschter).</summary>
    public static async Task<Dictionary<Guid, long?>> DossierNumbersAsync(ProjectDbContext context, Guid tenantId, IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, long?>(dossierIds.Count);
        if (dossierIds.Count == 0)
        {
            return map;
        }

        var wanted = dossierIds.Select(DossierId.From).ToList();
        var rows = await context.Set<Dossier>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == tenantId && wanted.Contains(dossier.Id))
            .Select(dossier => new { dossier.Id, dossier.Number })
            .ToListAsync(cancellationToken);
        foreach (var dossier in rows)
        {
            map.TryAdd(dossier.Id.Value, dossier.Number);
        }

        return map;
    }

    /// <summary>Die bereits übernommenen Positionen unter den genannten alten Schlüsseln (auch gelöschte).</summary>
    public static async Task<Dictionary<int, RentImportExistingLine>> ExistingLinesAsync(WarehouseDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        if (legacyIds.Count == 0)
        {
            return [];
        }

        var found = await ExistingLinesQuery(context, tenantId, legacyIds.ToList()).ToListAsync(cancellationToken);
        return ToExistingLines(found);
    }

    /// <summary>
    /// Was <see cref="ExistingLinesAsync"/> liest: eigener Mandant, auch gelöschte Positionen (gelöscht wird
    /// mitgelesen, damit die Übernahme sie unberührt lässt), mit «fakturiert bis» und «Lagermiete» (Raster).
    /// </summary>
    public static IQueryable<RentImportExistingLineRow> ExistingLinesQuery(WarehouseDbContext context, Guid tenantId, List<int> legacyIds) =>
        context.Set<RentAccountLine>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(line => line.TenantId == tenantId && line.LegacyId != null && legacyIds.Contains(line.LegacyId!.Value))
            .Select(line => new RentImportExistingLineRow(line.LegacyId!.Value, line.Id, line.LegacyBilledThrough, line.IsWarehouseRent, line.IsDeleted));

    /// <summary>Die gelesenen Positionen nach altem Schlüssel; bei doppeltem Schlüssel gilt die erste.</summary>
    public static Dictionary<int, RentImportExistingLine> ToExistingLines(IEnumerable<RentImportExistingLineRow> rows)
    {
        var map = new Dictionary<int, RentImportExistingLine>();
        foreach (var row in rows)
        {
            map.TryAdd(row.LegacyId, new RentImportExistingLine(row.Id.Value, row.LegacyBilledThrough, row.IsWarehouseRent, row.IsDeleted));
        }

        return map;
    }

    /// <summary>
    /// Führt «fakturiert bis» bereits übernommener Positionen nach (Befehl «rent-accounts», Prüfbericht
    /// Mietperioden, Fehler A bis C), ohne die Positionen zu laden; Aufteilung nach
    /// <see cref="UpdateBilledThroughInChunksAsync"/>, Ziel nach <see cref="BilledThroughTargetsQuery"/>. Der Wert
    /// stammt nur aus dem Altsystem; das neue System ändert ihn nie (es führt <c>LastInvoicedThrough</c>), darum
    /// wird er ohne Prüfung der Änderung ersetzt.
    /// </summary>
    /// <returns>Anzahl geänderter Positionen.</returns>
    public static Task<int> UpdateBilledThroughAsync(
        WarehouseDbContext context,
        Guid tenantId,
        IReadOnlyList<RentBilledThroughChange> changes,
        CancellationToken cancellationToken) =>
        UpdateBilledThroughInChunksAsync(
            changes,
            (value, ids, token) => BilledThroughTargetsQuery(context, tenantId, ids)
                .ExecuteUpdateAsync(setters => setters.SetProperty(line => line.LegacyBilledThrough, value), token),
            UpdateChunkSize,
            cancellationToken);

    /// <summary>
    /// Die Positionen, deren «fakturiert bis» eine Anweisung von <see cref="UpdateBilledThroughAsync"/> setzt:
    /// die genannten Ids im eigenen Mandanten, ohne die im neuen System gelöschten (die bleiben unberührt).
    /// Die Filter des Modells sind aufgehoben und hier ausdrücklich gesetzt, weil das Werkzeug ohne
    /// angemeldeten Mandanten läuft.
    /// </summary>
    public static IQueryable<RentAccountLine> BilledThroughTargetsQuery(WarehouseDbContext context, Guid tenantId, List<RentAccountLineId> ids) =>
        context.Set<RentAccountLine>()
            .IgnoreQueryFilters()
            .Where(line => line.TenantId == tenantId && !line.IsDeleted && ids.Contains(line.Id));

    /// <summary>
    /// Teilt die Änderungen in Anweisungen: eine je neuem Wert (auch leer) und je höchstens
    /// <paramref name="chunkSize"/> Positionen, in der Reihenfolge des ersten Auftretens.
    /// </summary>
    /// <param name="changes">Die Änderungen.</param>
    /// <param name="execute">Setzt den Wert für die genannten Positionen; liefert die Anzahl geänderter.</param>
    /// <param name="chunkSize">Höchstens so viele Positionen je Anweisung.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Summe der geänderten Positionen.</returns>
    public static async Task<int> UpdateBilledThroughInChunksAsync(
        IReadOnlyList<RentBilledThroughChange> changes,
        Func<DateOnly?, List<RentAccountLineId>, CancellationToken, Task<int>> execute,
        int chunkSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(execute);
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkSize, 1);
        var updated = 0;
        foreach (var group in changes.GroupBy(change => change.LegacyBilledThrough))
        {
            foreach (var chunk in group.Select(change => RentAccountLineId.From(change.LineId)).Chunk(chunkSize))
            {
                updated += await execute(group.Key, [.. chunk], cancellationToken);
            }
        }

        return updated;
    }

    /// <summary>
    /// Positionen des Mietkontos nach altem Schlüssel, verfolgt und mit ihrem Journal (Befehl
    /// «rent-journal»; ein Block hält die Zeilen weniger Positionen).
    /// </summary>
    public static async Task<Dictionary<int, RentAccountLine>> LinesWithEntriesAsync(
        WarehouseDbContext context,
        Guid tenantId,
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken)
    {
        if (legacyIds.Count == 0)
        {
            return [];
        }

        var wanted = legacyIds.ToList();
        var lines = await context.Set<RentAccountLine>()
            .IgnoreQueryFilters()
            .Include(line => line.Entries)
            .AsSplitQuery()
            .Where(line => line.TenantId == tenantId && line.LegacyId != null && wanted.Contains(line.LegacyId!.Value))
            .ToListAsync(cancellationToken);
        return lines.ToDictionary(line => line.LegacyId!.Value);
    }

    /// <summary>
    /// Positionen des Mietkontos nach Id, ohne Verfolgung und mit ihrem Journal (Prüflauf
    /// «rent-period-check»).
    /// </summary>
    public static async Task<Dictionary<Guid, RentAccountLine>> LinesForCheckAsync(
        WarehouseDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> lineIds,
        CancellationToken cancellationToken)
    {
        if (lineIds.Count == 0)
        {
            return [];
        }

        var wanted = lineIds.Select(RentAccountLineId.From).ToList();
        var lines = await context.Set<RentAccountLine>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(line => line.Entries)
            .AsSplitQuery()
            .Where(line => line.TenantId == tenantId && wanted.Contains(line.Id))
            .ToListAsync(cancellationToken);
        return lines.ToDictionary(line => line.Id.Value);
    }

    /// <summary>Auftragspositionen nach altem Schlüssel für das Journal (nur Id, auch gelöschte).</summary>
    public static async Task<Dictionary<int, OrderTarget>> JournalPositionsAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyList<LegacyRentJournalRow> rows,
        CancellationToken cancellationToken) =>
        await PositionsAsync(context, tenantId, Keys(rows.Select(row => row.PositionId)), cancellationToken);

    /// <summary>
    /// Übernommene Rechnungsperioden mit altem Positionsschlüssel und ohne Verweis (Befehl «rent-links»),
    /// nach ihrem alten Schlüssel geblättert (Index (tenant_id, legacy_id)). Nur übernommene Perioden
    /// tragen einen alten Positionsschlüssel.
    /// </summary>
    public static IQueryable<InvoiceLinePeriod> UnlinkedPeriodsQuery(InvoiceDbContext context, Guid tenantId, int afterLegacyId) =>
        context.Set<InvoiceLinePeriod>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(period => period.TenantId == tenantId
                && period.LegacyId != null
                && period.LegacyId > afterLegacyId
                && period.RentAccountLineId == null
                && period.LegacyRentAccountLineId != null)
            .OrderBy(period => period.LegacyId);

    /// <summary>
    /// Übernommene, nicht gelöschte Rechnungsperioden mit Beginn im Zeitraum (Prüflauf
    /// «rent-period-check»), nach altem Schlüssel geblättert (Index (tenant_id, legacy_id)).
    /// </summary>
    public static IQueryable<InvoiceLinePeriod> CheckPeriodsQuery(InvoiceDbContext context, Guid tenantId, DateOnly from, DateOnly to, int afterLegacyId) =>
        context.Set<InvoiceLinePeriod>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(period => period.TenantId == tenantId
                && !period.IsDeleted
                && period.LegacyId != null
                && period.LegacyId > afterLegacyId
                && period.DateFrom >= from
                && period.DateFrom <= to)
            .OrderBy(period => period.LegacyId);

    /// <summary>Alte Schlüssel ohne 0 und Doppel.</summary>
    public static List<int> Keys(IEnumerable<int> values) => [.. values.Where(value => value > 0).Distinct()];
}
