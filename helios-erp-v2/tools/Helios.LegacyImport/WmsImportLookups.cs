using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Nachschlagetabellen der WMS-Übernahme (Paket WU). Die Stammdaten des WMS sind klein (11 Lagerkunden, 3'453
// Kundenartikel, 6'388 Orte) und liegen als Ganzes im Speicher; jede Abfrage hat eine Obergrenze und bricht bei
// Überschreitung ab, bevor etwas gespeichert wird. Grosse Tabellen (Seriennummern, Journale) werden je Block über
// den alten Schlüssel nachgeschlagen (eindeutige Indizes (tenant_id, legacy_id) bzw. (tenant_id, origin, legacy_id)
// und (tenant_id, entity, legacy_id) von wms_legacy_keys).

/// <summary>Bereich mit seinen Sparten nach Nummer.</summary>
internal sealed record WmsDepartmentChoice(Guid Id, int Number, bool IsDeleted, IReadOnlyDictionary<int, Guid> BranchesByNumber);

/// <summary>Das jüngste Lager-Dossier eines Kunden (Bereich, Sparte, Zuständige).</summary>
internal sealed record WmsDossierChoice(
    Guid DossierId,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? ResponsibleUserId,
    Guid? ConsultantUserId,
    Guid? SalesUserId,
    Guid? ChecklistId);

/// <summary>
/// Feste Zuständige der Monatsdossiers im Original (F-WK-20): ersetzt in Helios die Felder des Lagerkunden, wo kein
/// Lager-Dossier sie liefert (<c>wms-clients</c>). Ein Feld bleibt leer, wenn das Dossier-Modul den Benutzer für die
/// Rolle ablehnen würde (R-03).
/// </summary>
internal sealed record WmsDefaultResponsibles(Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId)
{
    /// <summary>Sachbearbeiter der Monatsdossiers aus dem Portal (<c>usp_WMS_ORDE_SaveOrder.sql:194</c>).</summary>
    public const int ResponsibleLegacyId = 669;

    /// <summary>Berater (<c>intExternalUserID</c>) aller Monatsdossiers.</summary>
    public const int ConsultantLegacyId = 220;

    /// <summary>Verkauf (<c>intAccountManagerUserID</c>) aller Monatsdossiers.</summary>
    public const int SalesLegacyId = 221;

    public static WmsDefaultResponsibles None { get; } = new(null, null, null);
}

/// <summary>Benutzer nach Helios-Id mit den Kennzeichen für R-03 und die Helios-Id nach altem Schlüssel.</summary>
internal sealed record WmsResponsibleCandidates(
    IReadOnlyDictionary<Guid, DossierResponsibleCandidate> ById,
    IReadOnlyDictionary<int, Guid> ByLegacyId)
{
    /// <summary>Der Verstoss gegen R-03 für diesen Benutzer in dieser Rolle; <c>null</c>, wenn er passt.</summary>
    public DossierResponsibilityProblem? Problem(DossierResponsibleRole role, Guid userId) =>
        DossierResponsibilityRules.CheckRole(role, ById.GetValueOrDefault(userId));

    /// <summary>Die festen Zuständigen des Originals, soweit das Dossier-Modul sie in der Rolle annimmt.</summary>
    public WmsDefaultResponsibles Defaults()
    {
        Guid? Take(DossierResponsibleRole role, int legacyId) =>
            ByLegacyId.TryGetValue(legacyId, out var id) && Problem(role, id) is null ? id : null;
        return new(
            Take(DossierResponsibleRole.Responsible, WmsDefaultResponsibles.ResponsibleLegacyId),
            Take(DossierResponsibleRole.Consultant, WmsDefaultResponsibles.ConsultantLegacyId),
            Take(DossierResponsibleRole.Sales, WmsDefaultResponsibles.SalesLegacyId));
    }
}

/// <summary>Ein Artikel des Helios-Artikelstamms mit Nummer (Zuordnung «erp-item»).</summary>
internal sealed record WmsErpItem(Guid Id, string Number);

internal static class WmsImportLookups
{
    /// <summary>Obergrenze der Stammdaten je Mandant (Lagerkunden, Kundenartikel, Gruppen, Benutzer, Dossiers).</summary>
    public const int MaxMasterRows = 100_000;

    /// <summary>Obergrenze der Altschlüssel einer Entität (Lagerjournal 29'159, Positionen der Aufträge).</summary>
    public const int MaxKeys = 500_000;

    /// <summary>Block der Abfragen über alte Schlüssel.</summary>
    public const int KeyBlock = 2_000;

    public static async Task<Dictionary<int, Guid>> LegacyKeysAsync(WarehouseDbContext context, Guid tenantId, string entity, CancellationToken cancellationToken)
    {
        // Index (tenant_id, entity, legacy_id).
        var keys = Limit(
            await context.Set<WmsLegacyKey>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(key => key.TenantId == tenantId && key.Entity == entity)
                .OrderBy(key => key.LegacyId)
                .Take(MaxKeys + 1)
                .Select(key => new { key.LegacyId, key.TargetId })
                .ToListAsync(cancellationToken),
            MaxKeys,
            "Altschlüssel " + entity);
        return keys.ToDictionary(key => key.LegacyId, key => key.TargetId);
    }

    public static async Task<Dictionary<int, WmsLegacyKey>> TrackedLegacyKeysAsync(WarehouseDbContext context, Guid tenantId, string entity, CancellationToken cancellationToken) =>
        Limit(
            await context.Set<WmsLegacyKey>()
                .IgnoreQueryFilters()
                .Where(key => key.TenantId == tenantId && key.Entity == entity)
                .OrderBy(key => key.LegacyId)
                .Take(MaxKeys + 1)
                .ToListAsync(cancellationToken),
            MaxKeys,
            "Altschlüssel " + entity)
        .ToDictionary(key => key.LegacyId);

    /// <summary>Benutzer gehören zu keiner Firma; gesucht wird über Personal-Nr. und Benutzernamen.</summary>
    public static async Task<List<(Guid Id, int? AbacusNumber, string UserName)>> UsersAsync(SystemAdminDbContext context, CancellationToken cancellationToken)
    {
        var users = Limit(
            await context.Users
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(user => !user.IsDeleted)
                .OrderBy(user => user.Id)
                .Take(MaxMasterRows + 1)
                .Select(user => new { user.Id, user.AbacusNumber, user.UserName })
                .ToListAsync(cancellationToken),
            MaxMasterRows,
            "Benutzer");
        return [.. users.Select(user => (user.Id.Value, user.AbacusNumber, user.UserName))];
    }

    /// <summary>
    /// Die Benutzer mit den Kennzeichen, die das Dossier-Modul bei den Zuständigen prüft (R-03): wählbar ist, wer der
    /// Firma zugeordnet, nicht gesperrt und nicht gelöscht ist (wie <c>DossierUserReader</c>).
    /// </summary>
    public static async Task<WmsResponsibleCandidates> ResponsibleCandidatesAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var members = (await context.Memberships
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(membership => membership.TenantId == tenantId && !membership.IsDeleted)
                .Select(membership => membership.UserId)
                .Take(MaxMasterRows)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var users = Limit(
            await context.Users
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderBy(user => user.Id)
                .Take(MaxMasterRows + 1)
                .Select(user => new { user.Id, user.LegacyId, user.IsFieldStaff, user.IsMiddleman, user.IsLocked, user.IsDeleted })
                .ToListAsync(cancellationToken),
            MaxMasterRows,
            "Benutzer");
        var candidates = users.ToDictionary(
            user => user.Id.Value,
            user => new DossierResponsibleCandidate(user.Id.Value, user.IsFieldStaff, user.IsMiddleman, members.Contains(user.Id) && !user.IsLocked && !user.IsDeleted));
        var byLegacyId = users
            .Where(user => user.LegacyId is not null && !user.IsDeleted)
            .GroupBy(user => user.LegacyId!.Value)
            .ToDictionary(group => group.Key, group => group.First().Id.Value);
        return new WmsResponsibleCandidates(candidates, byLegacyId);
    }

    public static async Task<List<WmsDepartmentChoice>> DepartmentsAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var departments = Limit(
            await context.Set<Department>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(department => department.TenantId == tenantId)
                .OrderBy(department => department.Id)
                .Take(MaxMasterRows + 1)
                .ToListAsync(cancellationToken),
            MaxMasterRows,
            "Bereiche");
        return
        [
            .. departments.Select(department => new WmsDepartmentChoice(
                department.Id.Value,
                department.Number,
                department.IsDeleted,
                department.Branches
                    .GroupBy(branch => branch.Number)
                    .ToDictionary(group => group.Key, group => group.First().Id.Value))),
        ];
    }

    /// <summary>Je Kunde das jüngste nicht gelöschte Lager-Dossier (<c>IsWarehouseDossier</c>; Entwurf 7.3).</summary>
    public static async Task<Dictionary<Guid, WmsDossierChoice>> WarehouseDossiersAsync(
        ProjectDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> customerIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsDossierChoice>();
        foreach (var block in customerIds.Distinct().Chunk(KeyBlock))
        {
            var rows = Limit(
                await context.Set<Dossier>()
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(dossier => dossier.TenantId == tenantId && !dossier.IsDeleted && dossier.IsWarehouseDossier
                        && dossier.CustomerId != null && block.Contains(dossier.CustomerId.Value))
                    .OrderBy(dossier => dossier.Id)
                    .Take(MaxMasterRows + 1)
                    .Select(dossier => new
                    {
                        dossier.Id,
                        CustomerId = dossier.CustomerId!.Value,
                        dossier.CreatedOn,
                        dossier.DepartmentId,
                        dossier.BranchId,
                        dossier.ResponsibleUserId,
                        dossier.ConsultantUserId,
                        dossier.SalesUserId,
                        dossier.ChecklistId,
                    })
                    .ToListAsync(cancellationToken),
                MaxMasterRows,
                "Lager-Dossiers");
            foreach (var group in rows.GroupBy(row => row.CustomerId))
            {
                var newest = group.OrderByDescending(row => row.CreatedOn).ThenByDescending(row => row.Id).First();
                result[group.Key] = new WmsDossierChoice(
                    newest.Id.Value,
                    newest.DepartmentId,
                    newest.BranchId,
                    newest.ResponsibleUserId,
                    newest.ConsultantUserId,
                    newest.SalesUserId,
                    newest.ChecklistId);
            }
        }

        return result;
    }

    /// <summary>Artikel des Helios-Artikelstamms mit altem Schlüssel und Nummer (Zuordnung «erp-item»).</summary>
    public static async Task<Dictionary<int, WmsErpItem>> ErpItemsAsync(ItemDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var items = Limit(
            await context.Set<ItemDefinition>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.TenantId == tenantId && item.LegacyId != null)
                .OrderBy(item => item.LegacyId)
                .Take(WarehouseImportLookups.MaxItems + 1)
                .Select(item => new { item.Id, LegacyId = item.LegacyId!.Value, item.Number })
                .ToListAsync(cancellationToken),
            WarehouseImportLookups.MaxItems,
            "übernommene Artikel");
        var map = new Dictionary<int, WmsErpItem>(items.Count);
        foreach (var item in items)
        {
            map.TryAdd(item.LegacyId, new WmsErpItem(item.Id.Value, item.Number));
        }

        return map;
    }

    /// <summary>Verfolgte Zeilen einer WMS-Tabelle mit altem Schlüssel (klein: Stamm des WMS).</summary>
    public static async Task<Dictionary<int, TEntity>> TrackedByLegacyIdAsync<TEntity>(
        IQueryable<TEntity> query,
        Func<TEntity, int?> legacyId,
        string what,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        var rows = Limit(await query.Take(MaxMasterRows + 1).ToListAsync(cancellationToken), MaxMasterRows, what);
        var map = new Dictionary<int, TEntity>(rows.Count);
        foreach (var row in rows)
        {
            if (legacyId(row) is { } id)
            {
                map.TryAdd(id, row);
            }
        }

        return map;
    }

    /// <summary>
    /// Trägt die Änderungen eines <see cref="WmsKeyBook"/> in den Kontext ein (neu oder umgezielt); gespeichert
    /// wird mit dem Aufrufer. Nachgeschlagen je Block über den Index (tenant_id, entity, legacy_id).
    /// </summary>
    public static async Task StageKeysAsync(WarehouseDbContext context, Guid tenantId, WmsKeyBook book, CancellationToken cancellationToken)
    {
        foreach (var block in book.Changes.Keys.Chunk(KeyBlock))
        {
            var known = await context.Set<WmsLegacyKey>()
                .IgnoreQueryFilters()
                .Where(key => key.TenantId == tenantId && key.Entity == book.Entity && block.Contains(key.LegacyId))
                .ToDictionaryAsync(key => key.LegacyId, cancellationToken);
            foreach (var legacyId in block)
            {
                var target = book.Changes[legacyId];
                if (known.TryGetValue(legacyId, out var key))
                {
                    key.Retarget(target);
                }
                else
                {
                    var created = WmsLegacyKey.Create(book.Entity, legacyId, target);
                    created.SetTenant(tenantId);
                    context.Add(created);
                }
            }
        }
    }

    /// <summary>
    /// Übernommene ERP-Aufträge nach altem Schlüssel (auch gelöschte), nur die genannten; je 2'000 Schlüssel eine
    /// Abfrage über den Index (tenant_id, legacy_id) von <c>orders</c> (161'000 Zeilen).
    /// </summary>
    public static async Task<Dictionary<int, OrderTarget>> OrderTargetsAsync(OrderDbContext context, Guid tenantId, IEnumerable<int> legacyIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, OrderTarget>();
        foreach (var block in legacyIds.Where(id => id > 0).Distinct().Chunk(KeyBlock))
        {
            var rows = await context.Set<OrderEntry>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(order => order.TenantId == tenantId && order.LegacyId != null && block.Contains(order.LegacyId.Value))
                .OrderBy(order => order.LegacyId)
                .Take(block.Length)
                .Select(order => new { order.Id, LegacyId = order.LegacyId!.Value, order.IsDeleted })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                map.TryAdd(row.LegacyId, new OrderTarget(row.Id.Value, row.IsDeleted));
            }
        }

        return map;
    }

    /// <summary>
    /// Übernommene ERP-Etappen nach altem Schlüssel (auch gelöschte), nur die genannten; je 2'000 Schlüssel eine
    /// Abfrage über den Index (tenant_id, legacy_id) von <c>order_tasks</c> (422'000 Zeilen).
    /// </summary>
    public static async Task<Dictionary<int, OrderTaskTarget>> TaskTargetsAsync(OrderDbContext context, Guid tenantId, IEnumerable<int> legacyIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, OrderTaskTarget>();
        foreach (var block in legacyIds.Where(id => id > 0).Distinct().Chunk(KeyBlock))
        {
            var rows = await context.Set<OrderTask>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(task => task.TenantId == tenantId && task.LegacyId != null && block.Contains(task.LegacyId.Value))
                .OrderBy(task => task.LegacyId)
                .Take(block.Length)
                .Select(task => new { task.Id, LegacyId = task.LegacyId!.Value, task.OrderId, task.IsOption, task.IsDeleted })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                map.TryAdd(row.LegacyId, new OrderTaskTarget(row.Id.Value, row.OrderId.Value, row.IsOption, row.IsDeleted));
            }
        }

        return map;
    }

    /// <summary>
    /// Übernommene ERP-Positionen nach altem Schlüssel, nur die genannten; je 2'000 Schlüssel eine Abfrage über den
    /// Index (tenant_id, legacy_id) von <c>order_positions</c> (1,25 Mio. Zeilen).
    /// </summary>
    public static async Task<Dictionary<int, Guid>> PositionIdsAsync(OrderDbContext context, Guid tenantId, IEnumerable<int> legacyIds, CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, Guid>();
        foreach (var block in legacyIds.Where(id => id > 0).Distinct().Chunk(KeyBlock))
        {
            foreach (var (legacyId, target) in await RentImportLookups.PositionsAsync(context, tenantId, block, cancellationToken))
            {
                map.TryAdd(legacyId, target.Id);
            }
        }

        return map;
    }

    /// <summary>
    /// Bestandszeilen an den genannten Orten (verfolgt; Abgleich am Stichtag). Je 2'000 Orte eine Abfrage über den
    /// Index (tenant_id, location_id, item_id).
    /// </summary>
    public static async Task<List<StockBalance>> TrackedBalancesAsync(WarehouseDbContext context, Guid tenantId, IEnumerable<Guid> locationIds, CancellationToken cancellationToken)
    {
        var result = new List<StockBalance>();
        foreach (var block in locationIds.Distinct().Select(id => new StorageLocationId(id)).Chunk(KeyBlock))
        {
            result.AddRange(Limit(
                await context.Set<StockBalance>()
                    .IgnoreQueryFilters()
                    .Where(balance => balance.TenantId == tenantId && block.Contains(balance.LocationId))
                    .OrderBy(balance => balance.LocationId)
                    .ThenBy(balance => balance.ItemId)
                    .Take(MaxMasterRows + 1)
                    .ToListAsync(cancellationToken),
                MaxMasterRows,
                "Bestandszeilen an WMS-Orten"));
            Limit(result, MaxKeys, "Bestandszeilen an WMS-Orten");
        }

        return result;
    }

    internal static List<T> Limit<T>(List<T> rows, int max, string what) =>
        rows.Count <= max
            ? rows
            : throw new InvalidDataException($"Der Mandant hat mehr als {max} {what}; die Übernahme ist dafür nicht ausgelegt.");
}
