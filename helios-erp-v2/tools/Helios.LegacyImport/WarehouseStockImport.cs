using System.Globalization;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Bestände (Befehl <c>warehouse-stock</c>; Entwurf Lager 7): <c>tblWarehouseDetail</c> mit der
/// Zuordnung Typ 7 wird <c>stock_balances</c>. Vorher: <c>items</c>, <c>warehouse-locations</c>. Danach
/// <c>warehouse-movements</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Nur Zeilen der Firma mit Detail und Zuordnung nicht gelöscht und <c>decQty</c> &gt; 0 (auch unter 1, F-L05).</item>
/// <item>Mehrere Zeilen je Ort und Artikel werden summiert; «Bestand seit» = frühestes <c>dtmCreatedDate</c>.</item>
/// <item>(Gesamtplan G-W05) Der Vergleich je Artikel liest <c>tblItem.json</c> der Übernahme <c>items</c>
/// (<c>decQtyTotal</c>); fehlt die Datei, entfällt nur der Vergleich.</item>
/// <item>Wiederholbar: besteht für Ort und Artikel schon eine Bestandszeile, bleibt sie, wie sie ist. Nur vor der
/// Einführung: Bestehen schon Bewegungen aus Helios (Herkunft nicht «Übernahme»), bricht der Befehl ab, weil eine
/// in Helios ausgebuchte Bestandszeile gelöscht ist (Menge 0, Entwurf Lager 3.2) und sonst neu entstünde.</item>
/// <item>Gültige Zeilen, die keinen Ort im neuen System finden (Ort fehlt, gelöscht, unter einem gelöschten Ort,
/// keine Art mit Bestand) oder deren Artikel fehlt, nennt der Bericht mit der Menge je Artikel und Grund.</item>
/// </list>
/// </remarks>
public static class WarehouseStockImport
{
    public const string Command = "warehouse-stock";

    public const string DetailFile = "tblWarehouseDetail.json";

    /// <summary>Export der Übernahme <c>items</c> (nur Vergleich).</summary>
    public const string ItemFile = "tblItem.json";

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
        var detailPath = OrderImportRunner.RequireFile(exportDirectory, DetailFile);
        var itemPath = Path.Combine(Path.GetFullPath(exportDirectory), ItemFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblWarehouseDetail (Vergleich: tblItem.decQtyTotal aus items)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var flow = new WarehouseStockImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Items = await WarehouseImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            Locations = await WarehouseImportLookups.LocationIndexAsync(warehouse, tenantId, cancellationToken),
            ExistingBalances = await WarehouseImportLookups.BalanceKeysAsync(warehouse, tenantId, cancellationToken),
            HasOwnMovements = await WarehouseImportLookups.HasOwnMovementsAsync(warehouse, tenantId, cancellationToken),
            Persist = async (balances, token) =>
            {
                warehouse.AddRange(balances);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
            },
        };

        await flow.RunAsync(detailPath, File.Exists(itemPath) ? itemPath : null, cancellationToken);
        return report;
    }
}

/// <summary>
/// Ablauf von <c>warehouse-stock</c> ohne Datenbank: Artikel, Orte, bestehende Bestände und das Speichern
/// kommen von aussen, damit Auswahl, Summierung, Vergleich und Wiederholbarkeit ohne Datenbank prüfbar sind.
/// </summary>
internal sealed class WarehouseStockImportFlow
{
    public const string WithoutMapping = "Bestandszeile ohne Zuordnung (Typ 7), also ohne Ort; nicht übernommen";

    public const string NegativeQuantity = "Menge negativ; nicht übernommen";

    public const string LocationMissing = "Ort der Zuordnung (intParentID) nicht übernommen; nicht übernommen";

    public const string LocationNotStock = "Bestand an Lagerhaus, Stockwerk oder Gestell; nicht übernommen";

    public const string LocationDeleted = "Ort im neuen System gelöscht (Zuordnung oder Stammzeile gelöscht); nicht übernommen";

    public const string LocationUnderDeleted =
        "Ort gelöscht, übergeordneter Ort ebenfalls gelöscht (im Original verfügbar nur mit nicht gelöschter Freigabe am übergeordneten Ort, udf_ITEM_GetItemStockQty); nicht übernommen";

    public const string ItemDeviation = "Summe der Bestandszeilen weicht von tblItem.decQtyTotal ab (nur Vergleich; der gespeicherte Zähler entfällt, W-L08)";

    public const string OwnMovementsExist =
        "Im neuen System bestehen schon Lagerbewegungen aus Helios (Maske, Scanner oder Inventur). warehouse-stock läuft nur vor der Einführung: " +
        "eine in Helios ausgebuchte Bestandszeile ist gelöscht (Menge 0) und entstünde sonst mit der alten Menge neu.";

    /// <summary>Gründe der Mengenliste «Bestand nicht übernommen» (Bericht je Artikel).</summary>
    public const string DiscardLocationMissing = "Ort fehlt";

    public const string DiscardLocationNotStock = "Lagerhaus, Stockwerk oder Gestell";

    public const string DiscardLocationDeleted = "Ort gelöscht";

    public const string DiscardLocationUnderDeleted = "Ort unter gelöschtem Ort";

    public const string DiscardItemMissing = "Artikel fehlt";

    public const string DiscardSumInvalid = "Summe ausserhalb der zulässigen Menge";

    private const string Column = LegacyWarehouseDetailRow.IdColumn;

    private static readonly string[] _discardOrder =
        [DiscardLocationMissing, DiscardLocationNotStock, DiscardLocationDeleted, DiscardLocationUnderDeleted, DiscardItemMissing, DiscardSumInvalid];

    // Grund → intItemID → Menge der gültigen, aber nicht übernommenen Zeilen.
    private readonly Dictionary<string, SortedDictionary<int, decimal>> _discarded = new(StringComparer.Ordinal);

    public required OrderImportRun Run { get; init; }

    /// <summary><c>intItemID</c> → Id des Artikels.</summary>
    public required IReadOnlyDictionary<int, Guid> Items { get; init; }

    public required WarehouseLocationIndex Locations { get; init; }

    /// <summary>(Ort, Artikel) der Bestandszeilen vor dem Lauf.</summary>
    public required IReadOnlySet<(StorageLocationId LocationId, Guid ItemId)> ExistingBalances { get; init; }

    /// <summary>Im neuen System bestehen schon Bewegungen mit einer anderen Herkunft als «Übernahme».</summary>
    public bool HasOwnMovements { get; init; }

    /// <summary>Fügt die neuen Bestandszeilen hinzu und speichert (nicht im Probelauf).</summary>
    public required Func<IReadOnlyList<StockBalance>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Die in diesem Lauf angelegten Bestandszeilen (auch im Probelauf).</summary>
    public List<StockBalance> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string detailPath, string? itemPath, CancellationToken cancellationToken)
    {
        if (HasOwnMovements)
        {
            throw new InvalidDataException(OwnMovementsExist);
        }

        var exported = await OrderRowReader.ReadAllAsync(detailPath, LegacyWarehouseDetailRow.Parse, cancellationToken);
        Report.Count("tblWarehouseDetail: Exportzeilen (mit Zuordnung Typ 7)", exported.Count);
        var details = Distinct(exported);
        Report.SourceRows += details.Count;

        var legacySums = new Dictionary<int, decimal>();
        var groups = new Dictionary<(StorageLocationId LocationId, Guid ItemId), List<LegacyWarehouseDetailRow>>();
        foreach (var row in details)
        {
            if (Accept(row, legacySums) is { } key)
            {
                if (!groups.TryGetValue(key, out var list))
                {
                    list = [];
                    groups[key] = list;
                }

                list.Add(row);
            }
        }

        var importedSum = 0m;
        foreach (var (key, rows) in groups)
        {
            if (ExistingBalances.Contains(key))
            {
                Report.Unchanged += rows.Count;
                continue;
            }

            var quantity = rows.Sum(row => row.Quantity);
            if (!WarehouseValues.IsPositiveQuantity(quantity))
            {
                Report.NotImported += rows.Count;
                rows.ForEach(row =>
                {
                    Run.Findings.Add("Summe je Ort und Artikel ausserhalb der zulässigen Menge; nicht übernommen", Column, row.Id);
                    Discard(DiscardSumInvalid, row);
                });
                continue;
            }

            var first = rows.OrderBy(row => row.Stamp.CreatedAt ?? DateTime.MaxValue).ThenBy(row => row.Id).First();
            var balance = StockBalance.Open(
                StockBalanceId.New(),
                key.LocationId,
                key.ItemId,
                quantity,
                first.Stamp.CreatedAt is { } created ? OrderImportRun.ToOffset(created) : Run.Now,
                rows.Min(row => row.Id));
            Run.Stamp(balance, first.Stamp);
            Created.Add(balance);
            Report.Imported += rows.Count;
            importedSum += quantity;
            if (rows.Count > 1)
            {
                Report.Count("Bestandszeilen summiert (mehrere je Ort und Artikel)", rows.Count);
                foreach (var row in rows.Where(row => row.Id != balance.LegacyDetailId))
                {
                    Run.Findings.Add(
                        string.Create(CultureInfo.InvariantCulture, $"mit weiteren Zeilen desselben Orts und Artikels summiert (Bestandszeile mit intDetailID {balance.LegacyDetailId})"),
                        Column,
                        row.Id);
                }
            }
        }

        Report.Count("Bestandszeilen angelegt", Created.Count);
        var discardedSum = _discarded.Values.Sum(items => items.Values.Sum());
        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Menge gesamt: gültige Zeilen im Export {WarehouseLegacyValues.Amount(legacySums.Values.Sum())}, übernommen {WarehouseLegacyValues.Amount(importedSum)}, " +
            $"nicht übernommen {WarehouseLegacyValues.Amount(discardedSum)}."));
        ReportDiscarded();
        await CompareAsync(itemPath, legacySums, cancellationToken);

        if (!Run.DryRun && Created.Count > 0)
        {
            await Persist(Created, cancellationToken);
            Report.Batches++;
        }

        Run.Finish();
    }

    /// <summary>
    /// Eine Bestandszeile mit zwei Zuordnungen Typ 7 erscheint im Export zweimal (Verbund über <c>intElementID</c>):
    /// es gilt die mit nicht gelöschter Zuordnung und dem kleinsten Schlüssel der Zuordnung.
    /// </summary>
    private List<LegacyWarehouseDetailRow> Distinct(IReadOnlyList<LegacyWarehouseDetailRow> rows)
    {
        var result = new List<LegacyWarehouseDetailRow>(rows.Count);
        foreach (var group in rows.GroupBy(row => row.Id).OrderBy(group => group.Key))
        {
            var chosen = group
                .OrderBy(row => row.MappingId is null)
                .ThenBy(row => row.IsMappingDeleted)
                .ThenBy(row => row.MappingId ?? int.MaxValue)
                .First();
            if (group.Count() > 1)
            {
                Run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Bestandszeile mit mehreren Zuordnungen (Typ 7); es gilt die Zuordnung {chosen.MappingId}"),
                    Column,
                    group.Key);
            }

            result.Add(chosen);
        }

        return result;
    }

    /// <summary>Prüft eine Zeile (Entwurf Lager 7); liefert Ort und Artikel oder <c>null</c> (gezählt).</summary>
    private (StorageLocationId LocationId, Guid ItemId)? Accept(LegacyWarehouseDetailRow row, Dictionary<int, decimal> legacySums)
    {
        if (!Run.BelongsToCompany(row))
        {
            Report.OtherCompany++;
            return null;
        }

        if (row.IsDeleted)
        {
            Report.SkippedDeleted++;
            Report.Count("Bestandszeile gelöscht; nicht übernommen");
            return null;
        }

        if (row.MappingId is null)
        {
            Report.NotImported++;
            Run.Findings.Add(WithoutMapping, Column, row.Id);
            return null;
        }

        if (row.IsMappingDeleted)
        {
            Report.SkippedDeleted++;
            Report.Count("Zuordnung der Bestandszeile gelöscht; nicht übernommen");
            return null;
        }

        if (row.Quantity < 0m)
        {
            Report.NotImported++;
            Run.Findings.Add(NegativeQuantity, Column, row.Id);
            return null;
        }

        if (row.Quantity == 0m)
        {
            Report.NotImported++;
            Report.Count("Menge 0 (leer); nicht übernommen");
            return null;
        }

        // Gültig im Sinn des Originals: zählt zum Vergleich mit decQtyTotal, auch wenn der Ort hier fehlt.
        legacySums[row.ItemId] = legacySums.GetValueOrDefault(row.ItemId) + row.Quantity;
        if (row.ReservedQuantity != 0m)
        {
            Report.Count("nur gezählt: decQtyReserved gesetzt");
        }

        if (row.RentAccountId != 0)
        {
            Report.Count("nur gezählt: intRentAcountID gesetzt");
        }

        var location = Locations.ByMapping(row.ParentMappingId);
        if (location is null)
        {
            Report.NotImported++;
            Run.Findings.Add(LocationMissing, Column, row.Id);
            Discard(DiscardLocationMissing, row);
            return null;
        }

        if (!LocationRules.IsStockLocation(location.Kind))
        {
            Report.NotImported++;
            Run.Findings.Add(LocationNotStock, Column, row.Id);
            Discard(DiscardLocationNotStock, row);
            return null;
        }

        if (location.IsDeleted)
        {
            // Fach unter einem gelöschten Gestell: im neuen System mitgelöscht (warehouse-locations), im Original
            // verfügbar und als Quelle angeboten (usp_WARE_GetWarehouseMappingParentElement prüft nur die eigene Zuordnung).
            var underDeleted = Locations.IsUnderDeletedLocation(location.Id);
            Report.NotImported++;
            Run.Findings.Add(underDeleted ? LocationUnderDeleted : LocationDeleted, Column, row.Id);
            Discard(underDeleted ? DiscardLocationUnderDeleted : DiscardLocationDeleted, row);
            return null;
        }

        if (!Items.TryGetValue(row.ItemId, out var itemId))
        {
            Report.Failed++;
            Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.NotTaken, row.ItemId, Column, row.Id);
            Discard(DiscardItemMissing, row);
            return null;
        }

        return (location.Id, itemId);
    }

    /// <summary>Merkt die Menge einer gültigen, aber nicht übernommenen Zeile je Grund und Artikel.</summary>
    private void Discard(string reason, LegacyWarehouseDetailRow row)
    {
        if (!_discarded.TryGetValue(reason, out var items))
        {
            items = [];
            _discarded[reason] = items;
        }

        items[row.ItemId] = items.GetValueOrDefault(row.ItemId) + row.Quantity;
    }

    /// <summary>
    /// Je Grund eine Zeile: Anzahl Artikel, Menge und die Menge je <c>intItemID</c> (höchstens
    /// <see cref="OrderFindings.MaxIdsPerIssue"/> Artikel, danach die Anzahl der übrigen).
    /// </summary>
    private void ReportDiscarded()
    {
        foreach (var reason in _discardOrder)
        {
            if (!_discarded.TryGetValue(reason, out var items))
            {
                continue;
            }

            var shown = string.Join(
                ", ",
                items.Take(OrderFindings.MaxIdsPerIssue).Select(item => string.Create(CultureInfo.InvariantCulture, $"{item.Key}: {WarehouseLegacyValues.Amount(item.Value)}")));
            var more = items.Count > OrderFindings.MaxIdsPerIssue
                ? string.Create(CultureInfo.InvariantCulture, $" … und {items.Count - OrderFindings.MaxIdsPerIssue} weitere")
                : string.Empty;
            Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Bestand nicht übernommen, {reason}: {items.Count} Artikel, Menge {WarehouseLegacyValues.Amount(items.Values.Sum())} (intItemID: Menge – {shown}{more})."));
        }
    }

    /// <summary>Vergleich je Artikel mit <c>tblItem.decQtyTotal</c> (Entwurf Lager 7: nur Zählung der Abweichungen).</summary>
    private async Task CompareAsync(string? itemPath, Dictionary<int, decimal> legacySums, CancellationToken cancellationToken)
    {
        if (itemPath is null)
        {
            Report.Issues.Add("tblItem.json der Übernahme items fehlt im Export-Ordner; der Vergleich mit decQtyTotal entfällt.");
            return;
        }

        var items = await OrderRowReader.ReadAllAsync(itemPath, LegacyItemQuantityRow.Parse, cancellationToken);
        var seen = new HashSet<int>();
        var equal = 0;
        foreach (var item in items.Where(Run.BelongsToCompany))
        {
            if (!seen.Add(item.Id))
            {
                continue;
            }

            if (legacySums.GetValueOrDefault(item.Id) == item.QuantityTotal)
            {
                equal++;
                continue;
            }

            Run.Findings.Add(ItemDeviation, LegacyItemQuantityRow.IdColumn, item.Id);
        }

        foreach (var missing in legacySums.Keys.Where(id => !seen.Contains(id)).Order())
        {
            Run.Findings.Add("Artikel der Bestandszeilen fehlt in tblItem.json", LegacyItemQuantityRow.IdColumn, missing);
        }

        Report.Count("Vergleich: Artikel mit Summe = decQtyTotal", equal);
        Report.Count("Vergleich: Artikel mit Summe ≠ decQtyTotal", Run.Findings.CountOf(ItemDeviation));
    }
}
