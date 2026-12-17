using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt Gruppen, Kategorien, Hersteller und Kundenartikel des WMS (Befehl <c>wms-items</c>; Entwurf 7.1, 7.3).
/// Vorher: <c>wms-clients</c>, <c>items</c>. Artikel ohne Lagerkunde werden über gleichen <c>intItemID</c> und
/// gleiche Nummer dem Helios-Artikelstamm zugeordnet (<c>wms_legacy_keys</c>, «erp-item»).
/// </summary>
public static class WmsItemImport
{
    public const string Command = "wms-items";

    public const string GroupFile = "WMS_tblItemGroup.json";

    public const string CategoryFile = "WMS_tblItemCategory.json";

    public const string ManufacturerFile = "WMS_tblItemManufacturer.json";

    public const string ItemFile = "WMS_tblItem.json";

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
        return OrderImportRunner.RunAsync(reportPath, () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var itemPath = OrderImportRunner.RequireFile(exportDirectory, ItemFile);
        var groupPath = OrderImportRunner.RequireFile(exportDirectory, GroupFile);
        var categoryPath = OrderImportRunner.RequireFile(exportDirectory, CategoryFile);
        var manufacturerPath = OrderImportRunner.RequireFile(exportDirectory, ManufacturerFile);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblItemGroup, tblItemCategory, tblItemManufacturer, tblItem des WMS",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var erpKeys = new WmsKeyBook(WmsLegacyEntities.ErpItem, await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.ErpItem, cancellationToken));
        var flow = new WmsItemImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = (await WmsImportLookups.TrackedByLegacyIdAsync(
                    warehouse.Set<WmsClient>().IgnoreQueryFilters().AsNoTracking().Where(client => client.TenantId == tenantId && !client.IsDeleted),
                    client => client.LegacyId,
                    "Lagerkunden",
                    cancellationToken))
                .ToDictionary(entry => entry.Key, entry => entry.Value.Id),
            Countries = await OrderImportLookups.CountriesAsync(services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken),
            ErpItems = await WmsImportLookups.ErpItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken),
            ErpKeys = erpKeys,
            Groups = await WmsImportLookups.TrackedByLegacyIdAsync(
                warehouse.Set<WmsItemGroup>().IgnoreQueryFilters().Where(group => group.TenantId == tenantId), group => group.LegacyId, "Artikelgruppen", cancellationToken),
            Categories = await WmsImportLookups.TrackedByLegacyIdAsync(
                warehouse.Set<WmsItemCategory>().IgnoreQueryFilters().Where(category => category.TenantId == tenantId), category => category.LegacyId, "Kategorien", cancellationToken),
            Manufacturers = await WmsImportLookups.TrackedByLegacyIdAsync(
                warehouse.Set<WmsManufacturer>().IgnoreQueryFilters().Where(manufacturer => manufacturer.TenantId == tenantId), manufacturer => manufacturer.LegacyId, "Hersteller", cancellationToken),
            Items = await WmsImportLookups.TrackedByLegacyIdAsync(
                warehouse.Set<WmsItem>().IgnoreQueryFilters().Where(item => item.TenantId == tenantId), item => item.LegacyId, "Kundenartikel", cancellationToken),
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await WmsImportLookups.StageKeysAsync(warehouse, tenantId, erpKeys, token);
                await warehouse.SaveChangesAsync(token);
                erpKeys.Saved();
            },
            FillManufacturersAsync = async (fills, token) =>
            {
                // Nach dem Speichern (die Kopien gibt es dann): nur das leere Feld, ohne Änderungs-Angaben. So bleibt ein in
                // Helios geänderter Kundenartikel als geändert erkannt und wird später nicht überschrieben.
                foreach (var fill in fills)
                {
                    var itemId = fill.Item;
                    WmsManufacturerId? manufacturer = fill.Manufacturer;
                    await warehouse.Set<WmsItem>().IgnoreQueryFilters()
                        .Where(item => item.TenantId == tenantId && item.Id == itemId && item.ManufacturerId == null)
                        .ExecuteUpdateAsync(update => update.SetProperty(item => item.ManufacturerId, manufacturer), token);
                }
            },
        };

        await flow.RunAsync(groupPath, categoryPath, manufacturerPath, itemPath, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-items</c> ohne Datenbank.</summary>
internal sealed class WmsItemImportFlow
{
    public const string NoClient = "ohne Lagerkunde bzw. Lagerkunde nicht übernommen; nicht übernommen";

    public const string ErpItemMissing = "kein Kundenartikel und kein Helios-Artikel mit gleichem Schlüssel und gleicher Nummer; nicht zugeordnet";

    public const string DuplicateNumber = "Nummer je Lagerkunde doppelt (WR-11: Prüfung nur im Befehl, kein Index); übernommen, vor dem Stichtag bereinigen";

    public const string OtherGroupType = "Kundenartikel in einer Artikelgruppe einer anderen Art als 1 (Liste 1078); übernommen wie usp_ITEM_GetItemList (Lagerkunde des Artikels und der Gruppe)";

    public const string ForeignMaster = "Gruppe oder Kategorie gehört zu einem anderen Lagerkunden (WR-10); ohne diesen Verweis übernommen";

    /// <summary>Zähler: neue Kopie eines Herstellers eines anderen Lagerkunden (WR-10 bleibt, Nachbesserung WU2).</summary>
    public const string ManufacturerCopied = "Hersteller als Kopie für den Lagerkunden angelegt";

    /// <summary>Zähler je Kundenartikel: Hersteller eines anderen Lagerkunden durch den gleichnamigen des eigenen ersetzt.</summary>
    public const string ManufacturerNamesake = "gleichnamiger Hersteller des Lagerkunden verwendet";

    /// <summary>Zähler je Kundenartikel: verweist auf die Kopie des Herstellers (neu oder aus einem früheren Lauf).</summary>
    public const string ManufacturerCopyUsed = "Kundenartikel mit der Kopie des Herstellers eines anderen Lagerkunden";

    /// <summary>Zähler: Kundenartikel bisher ohne Hersteller (WR-10) erhält ihn jetzt.</summary>
    public const string ManufacturerFilled = "Hersteller nachgetragen (Kundenartikel bisher ohne Hersteller)";

    /// <summary>Befund mit dem alten Schlüssel des Originals (Herkunft jeder Kopie).</summary>
    public const string ManufacturerCopyOrigin =
        "Hersteller eines anderen Lagerkunden für den Lagerkunden des Artikels kopiert (WR-10); genannt das Original, die Kopie trägt den alten Schlüssel −(Lagerkunde × 100'000 + Hersteller)";

    public const string ForeignManufacturer =
        "Hersteller gehört zu einem anderen Lagerkunden (WR-10), keine Kopie möglich (Original gelöscht, Kopie in Helios gelöscht oder Schlüssel zu gross); ohne Hersteller übernommen";

    /// <summary>Faktor des alten Schlüssels einer Kopie: −(Lagerkunde × Faktor + Hersteller).</summary>
    public const int CopyKeyFactor = 100_000;

    public const string SerialFlagKept = "«mit Seriennummern» im Altsystem geändert; bleibt wie übernommen (WR-13, nur mit AlignSerialStock zu klären)";

    public const string Rejected = "von der Regel abgelehnt; nicht übernommen";

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, WmsClientId> Clients { get; init; }

    public required IReadOnlyDictionary<int, Guid> Countries { get; init; }

    public required IReadOnlyDictionary<int, WmsErpItem> ErpItems { get; init; }

    public required WmsKeyBook ErpKeys { get; init; }

    public required Dictionary<int, WmsItemGroup> Groups { get; init; }

    public required Dictionary<int, WmsItemCategory> Categories { get; init; }

    public required Dictionary<int, WmsManufacturer> Manufacturers { get; init; }

    public required Dictionary<int, WmsItem> Items { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    /// <summary>Trägt nach <see cref="Persist"/> den Hersteller in Kundenartikeln mit leerem Feld nach (in Helios geänderte Artikel).</summary>
    public Func<IReadOnlyList<WmsManufacturerFill>, CancellationToken, Task>? FillManufacturersAsync { get; init; }

    /// <summary>In Helios geänderte Kundenartikel ohne Hersteller, die ihn jetzt erhalten.</summary>
    public List<WmsManufacturerFill> ManufacturerFills { get; } = [];

    private readonly Dictionary<int, WmsManufacturerRow> _manufacturerRows = [];

    // Gleichnamige Hersteller je Lagerkunde (Firma ohne Leerzeichen am Rand, ohne Rücksicht auf Gross- und Kleinschreibung).
    private Dictionary<(WmsClientId Client, string Company), WmsManufacturer>? _namesakes;

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string groupPath, string categoryPath, string manufacturerPath, string itemPath, CancellationToken cancellationToken)
    {
        var items = await WmsImportSource.ReadAllAsync(itemPath, WmsItemRow.Parse, WmsImportSource.WmsDatabase, false, cancellationToken);
        var groups = await WmsImportSource.ReadAllAsync(groupPath, WmsItemGroupRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var categories = await WmsImportSource.ReadAllAsync(categoryPath, WmsItemCategoryRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        var manufacturers = await WmsImportSource.ReadAllAsync(manufacturerPath, WmsManufacturerRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        foreach (var row in manufacturers)
        {
            _manufacturerRows.TryAdd(row.Id, row);
        }

        var added = new List<object>();
        Master(groups, Groups, "Artikelgruppen", added, (row, client) =>
        {
            var (name, translations, _) = WmsLegacyValues.Texts(row.Names);
            var data = new WmsItemGroupData(row.Number ?? string.Empty, name, WmsImportJson.Translations(("Name", translations)), row.Type, row.IsAccessories, row.IsOrderable, row.SortOrder);
            return (() => WmsItemGroup.Create(WmsItemGroupId.New(), client, data, row.Id), existing => existing.Update(data));
        });
        Master(categories, Categories, "Kategorien", added, (row, client) =>
        {
            var (name, translations, _) = WmsLegacyValues.Texts(row.Names);
            var data = new WmsItemCategoryData(row.Number ?? string.Empty, name, WmsImportJson.Translations(("Name", translations)));
            return (() => WmsItemCategory.Create(WmsItemCategoryId.New(), client, data, row.Id), existing => existing.Update(data));
        });
        Master(manufacturers, Manufacturers, "Hersteller", added, (row, client) =>
        {
            if (!string.IsNullOrWhiteSpace(row.State))
            {
                Report.Count("Hersteller mit Kanton/Staat (strState; nur gezählt)");
            }

            var data = new WmsManufacturerData(
                row.Company ?? string.Empty,
                row.Name ?? string.Empty,
                row.Street1 ?? string.Empty,
                row.Street2 ?? string.Empty,
                row.City ?? string.Empty,
                row.PostalCode ?? string.Empty,
                Run.Reference(Countries, row.CountryId, "intCountryID", "Land", WmsManufacturerRow.IdColumn, row.Id, true),
                row.Phone ?? string.Empty,
                row.Fax ?? string.Empty,
                row.Email ?? string.Empty,
                row.Website ?? string.Empty);
            return (() => WmsManufacturer.Create(WmsManufacturerId.New(), client, data, row.Id), existing => existing.Update(data));
        });
        ImportItems(items, added);
        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
            if (ManufacturerFills.Count > 0 && FillManufacturersAsync is not null)
            {
                await FillManufacturersAsync(ManufacturerFills, cancellationToken);
            }
        }
    }

    private void Master<TRow, TEntity>(
        List<TRow> rows,
        Dictionary<int, TEntity> existing,
        string what,
        List<object> added,
        Func<TRow, WmsClientId, (Func<TEntity> Create, Action<TEntity> Update)> build)
        where TRow : WmsLegacyRow
        where TEntity : Helios.Shared.Domain.Primitives.IAuditStamp, Helios.Shared.Domain.Primitives.ITenantStamp, Helios.Shared.Domain.Primitives.ISoftDeleteStamp
    {
        foreach (var row in rows.Where(row => Run.BelongsToCompany(row)))
        {
            var clientId = row switch
            {
                WmsItemGroupRow group => group.ClientId,
                WmsItemCategoryRow category => category.ClientId,
                WmsManufacturerRow manufacturer => manufacturer.ClientId,
                _ => 0,
            };
            if (row.IsDeleted)
            {
                // Im Altsystem nach einem früheren Lauf gelöscht: auch hier gelöscht (weich), sonst nicht übernommen.
                if (existing.TryGetValue(row.Id, out var deleted) && !deleted.IsDeleted)
                {
                    deleted.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                    Report.Count(what + " im Altsystem gelöscht; als gelöscht markiert");
                }
                else
                {
                    Report.Count(what + " gelöscht; nicht übernommen");
                }

                continue;
            }

            if (!Clients.TryGetValue(clientId, out var client))
            {
                Report.Count(what + " ohne Lagerkunde (Stamm des ERP-Teils); nicht übernommen");
                continue;
            }

            try
            {
                var (create, update) = build(row, client);
                if (existing.TryGetValue(row.Id, out var entity))
                {
                    update(entity);
                    if (entity.IsDeleted)
                    {
                        Restore(entity);
                        Report.Count(what + " wiederhergestellt (im Altsystem nicht mehr gelöscht)");
                    }

                    Report.Count(what + " nachgeführt");
                }
                else
                {
                    entity = create();
                    Run.Stamp(entity, row.Stamp);
                    existing[row.Id] = entity;
                    added.Add(entity);
                    Report.Count(what + " übernommen");
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", what, row.Id);
                Report.Failed++;
            }
        }
    }

    private static void Restore(object entity)
    {
        switch (entity)
        {
            case WmsItemGroup group:
                group.RestoreDeleted();
                break;
            case WmsItemCategory category:
                category.RestoreDeleted();
                break;
            case WmsManufacturer manufacturer:
                manufacturer.RestoreDeleted();
                break;
        }
    }

    private void ImportItems(List<WmsItemRow> rows, List<object> added)
    {
        var firstByNumber = rows
            .Where(row => !row.IsDeleted && IsClientItem(row))
            .GroupBy(row => (row.ClientId, Number: (row.Number ?? string.Empty).Trim().ToUpperInvariant()))
            .ToDictionary(group => group.Key, group => group.Min(row => row.Id));
        foreach (var row in rows)
        {
            Report.SourceRows++;
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            CountUnmapped(row);
            if (!IsClientItem(row))
            {
                MapErpItem(row);
                continue;
            }

            Items.TryGetValue(row.Id, out var existing);
            if (row.IsDeleted)
            {
                if (existing is { IsDeleted: false })
                {
                    existing.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                    Report.MarkedDeleted++;
                }
                else
                {
                    Report.SkippedDeleted++;
                }

                continue;
            }

            // WR-11 prüft der Befehl, nicht die Datenbank: Doppel werden übernommen und genannt (alle ausser dem ersten),
            // damit Bestand, Journal, Seriennummern und Auftragszeilen ihren Artikel behalten.
            if (firstByNumber[(row.ClientId, (row.Number ?? string.Empty).Trim().ToUpperInvariant())] != row.Id)
            {
                Run.Findings.Add(DuplicateNumber, WmsItemRow.IdColumn, row.Id);
            }

            if (row.GroupType != WmsLegacyValues.ClientItemGroupType)
            {
                Report.Count(OtherGroupType);
            }

            var client = Clients[row.ClientId];
            var untouched = existing is null || OrderImportRun.IsUntouchedSinceImport(existing, row.Stamp);

            // Der Hersteller zählt nur, wo er gesetzt wird: neu, unberührt, oder in Helios geändert mit leerem Feld.
            var manufacturer = untouched || existing!.ManufacturerId is null ? Manufacturer(row, client, added) : default;
            var data = Data(row, client, existing, manufacturer.Id);
            try
            {
                if (existing is null)
                {
                    var item = WmsItem.Create(WmsItemId.New(), data, row.Id);
                    Run.Stamp(item, row.Stamp);
                    Items[row.Id] = item;
                    added.Add(item);
                    Report.Imported++;
                }
                else if (untouched)
                {
                    var hadNone = existing.ManufacturerId is null;
                    existing.Update(data, hasSerialsOrStock: true);
                    if (existing.IsDeleted)
                    {
                        existing.RestoreDeleted();
                    }

                    if (hadNone && existing.ManufacturerId is not null && manufacturer.Foreign)
                    {
                        Report.Count(ManufacturerFilled);
                    }

                    Report.Updated++;
                }
                else
                {
                    // In Helios geändert: nur ein leeres Feld «Hersteller» wird nachgetragen (bisher ohne Hersteller, WR-10).
                    if (existing.ManufacturerId is null && manufacturer is { Foreign: true, Id: { } fill })
                    {
                        ManufacturerFills.Add(new WmsManufacturerFill(existing.Id, fill));
                        Report.Count(ManufacturerFilled);
                    }

                    Report.NotUpdatedChanged++;
                }
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", WmsItemRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }
    }

    /// <summary>
    /// Kundenartikel (Entwurf 2.4, 7.3; <c>usp_ITEM_GetItemList.sql:161-165</c>): Lagerkunde des Artikels übernommen und
    /// Gruppe eines Lagerkunden. Die Art der Gruppe filtert das Original nur auf Wunsch; sie entscheidet hier nicht.
    /// </summary>
    internal static bool IsClientItem(WmsItemRow row, Func<int, bool> clientImported) =>
        row.ClientId > 0 && clientImported(row.ClientId) && row.GroupClientId > 0;

    private bool IsClientItem(WmsItemRow row) => IsClientItem(row, Clients.ContainsKey);

    private void MapErpItem(WmsItemRow row)
    {
        if (row.IsDeleted)
        {
            Report.Count("übrige WMS-Artikel gelöscht; nicht zugeordnet");
            return;
        }

        if (row.ClientId > 0 && !Clients.ContainsKey(row.ClientId))
        {
            Run.Findings.Add(NoClient, WmsItemRow.IdColumn, row.Id);
        }

        if (ErpItems.TryGetValue(row.Id, out var erp)
            && string.Equals(erp.Number.Trim(), (row.Number ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
        {
            ErpKeys.Set(row.Id, erp.Id);
            Report.Count("übrige WMS-Artikel dem Helios-Artikelstamm zugeordnet");
        }
        else
        {
            Run.Findings.Add(ErpItemMissing, WmsItemRow.IdColumn, row.Id);
            Report.Count("übrige WMS-Artikel ohne Gegenstück");
        }
    }

    /// <summary>Alter Schlüssel der Kopie eines Herstellers für einen Lagerkunden; <c>null</c>, wenn er nicht passt.</summary>
    internal static int? CopyKey(int clientLegacyId, int manufacturerLegacyId) =>
        clientLegacyId > 0 && clientLegacyId < int.MaxValue / CopyKeyFactor && manufacturerLegacyId is > 0 and < CopyKeyFactor
            ? -((clientLegacyId * CopyKeyFactor) + manufacturerLegacyId)
            : null;

    /// <summary>
    /// Hersteller des Kundenartikels (WR-10 bleibt: nie über die Grenze des Lagerkunden). Gehört er einem anderen
    /// Lagerkunden, gilt der Reihe nach: die Kopie eines früheren Laufs (alter Schlüssel <see cref="CopyKey"/>), der
    /// gleichnamige Hersteller des eigenen Lagerkunden (Firma ohne Leerzeichen am Rand, ohne Rücksicht auf Gross- und
    /// Kleinschreibung), sonst eine neue Kopie mit allen Feldern des Originals.
    /// </summary>
    /// <returns>Der Hersteller und ob er für einen anderen Lagerkunden steht (Kopie oder gleichnamig).</returns>
    private (WmsManufacturerId? Id, bool Foreign) Manufacturer(WmsItemRow row, WmsClientId client, List<object> added)
    {
        if (row.ManufacturerId <= 0)
        {
            return (null, false);
        }

        if (!Manufacturers.TryGetValue(row.ManufacturerId, out var original))
        {
            Run.Findings.Missing("Stamm", "Gruppe, Kategorie oder Hersteller", OrderImportRun.TakenWithout, row.ManufacturerId, WmsItemRow.IdColumn, row.Id);
            return (null, false);
        }

        if (original.ClientId == client)
        {
            return (original.Id, false);
        }

        var key = CopyKey(row.ClientId, row.ManufacturerId);
        if (key is { } copyKey && Manufacturers.TryGetValue(copyKey, out var copy))
        {
            if (copy.IsDeleted)
            {
                Run.Findings.Add(ForeignManufacturer, WmsItemRow.IdColumn, row.Id);
                return (null, false);
            }

            Refresh(copy, original);
            Report.Count(ManufacturerCopyUsed);
            return (copy.Id, true);
        }

        if (Namesake(client, original.Company) is { } namesake)
        {
            Report.Count(ManufacturerNamesake);
            return (namesake.Id, true);
        }

        if (key is not { } newKey || original.IsDeleted)
        {
            Run.Findings.Add(ForeignManufacturer, WmsItemRow.IdColumn, row.Id);
            return (null, false);
        }

        try
        {
            var created = WmsManufacturer.Create(WmsManufacturerId.New(), client, DataOf(original), newKey);
            Run.Stamp(created, _manufacturerRows.TryGetValue(row.ManufacturerId, out var source) ? source.Stamp : row.Stamp);
            Manufacturers[newKey] = created;
            if (CompanyKey(created.Company) is { Length: > 0 } company)
            {
                Namesakes().TryAdd((client, company), created);
            }

            // Vor den Kundenartikeln speichern (Verweis).
            added.Insert(0, created);
            Report.Count(ManufacturerCopied);
            Report.Count(ManufacturerCopyUsed);
            Run.Findings.Add(ManufacturerCopyOrigin, WmsManufacturerRow.IdColumn, row.ManufacturerId);
            return (created.Id, true);
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"{Rejected} ({exception.Rule}); Kopie des Herstellers, Kundenartikel ohne Hersteller", WmsItemRow.IdColumn, row.Id);
            return (null, false);
        }
    }

    /// <summary>Eine unberührte Kopie folgt dem Original (wie ein Hersteller im Lauf nachgeführt wird).</summary>
    private void Refresh(WmsManufacturer copy, WmsManufacturer original)
    {
        if (original.LegacyId is { } legacyId
            && _manufacturerRows.TryGetValue(legacyId, out var source)
            && OrderImportRun.IsUntouchedSinceImport(copy, source.Stamp))
        {
            copy.Update(DataOf(original));
        }
    }

    private WmsManufacturer? Namesake(WmsClientId client, string company)
    {
        var key = CompanyKey(company);
        return key.Length == 0 ? null : Namesakes().GetValueOrDefault((client, key));
    }

    /// <summary>Einmal nach der Übernahme der Hersteller: zuerst die übernommenen (kleinster alter Schlüssel), dann die Kopien.</summary>
    private Dictionary<(WmsClientId Client, string Company), WmsManufacturer> Namesakes() =>
        _namesakes ??= Manufacturers.Values
            .Where(candidate => !candidate.IsDeleted && CompanyKey(candidate.Company).Length > 0)
            .OrderBy(candidate => candidate.LegacyId > 0 ? 0 : 1)
            .ThenBy(candidate => Math.Abs((long)(candidate.LegacyId ?? 0)))
            .GroupBy(candidate => (candidate.ClientId, CompanyKey(candidate.Company)))
            .ToDictionary(group => group.Key, group => group.First());

    private static string CompanyKey(string company) => (company ?? string.Empty).Trim().ToUpperInvariant();

    private static WmsManufacturerData DataOf(WmsManufacturer manufacturer) =>
        new(
            manufacturer.Company,
            manufacturer.Name,
            manufacturer.Street1,
            manufacturer.Street2,
            manufacturer.City,
            manufacturer.PostalCode,
            manufacturer.CountryId,
            manufacturer.Phone,
            manufacturer.Fax,
            manufacturer.Email,
            manufacturer.Website);

    private WmsItemData Data(WmsItemRow row, WmsClientId client, WmsItem? existing, WmsManufacturerId? manufacturer)
    {
        var (name, names, nameFallback) = WmsLegacyValues.Texts(row.Names);
        var (description, descriptions, _) = WmsLegacyValues.Texts(row.Descriptions);
        if (nameFallback)
        {
            Report.Count("Kundenartikel ohne deutschen Namen (Ersatz aus einer anderen Sprache)");
        }

        var hasSerials = row.HasSerialNumbers;
        if (existing is not null && existing.HasSerialNumbers != hasSerials)
        {
            Run.Findings.Add(SerialFlagKept, WmsItemRow.IdColumn, row.Id);
            hasSerials = existing.HasSerialNumbers;
        }

        return new WmsItemData(
            client,
            row.Number ?? string.Empty,
            row.Number1 ?? string.Empty,
            row.Number2 ?? string.Empty,
            row.Number3 ?? string.Empty,
            row.Number4 ?? string.Empty,
            name,
            description,
            WmsImportJson.Translations(("Name", names), ("Description", descriptions)),
            SameClient(Groups, row.GroupId, client, group => group.ClientId, group => group.Id, row.Id),
            SameClient(Categories, row.CategoryId, client, category => category.ClientId, category => category.Id, row.Id),
            manufacturer,
            Math.Max(0, row.Unit),
            row.PurchasePrice,
            row.Volume,
            row.Weight,
            row.Length,
            row.Width,
            row.Height,
            row.MinQuantity,
            row.MaxQuantity,
            row.QuantityInBox,
            row.QuantityOnPallet,
            row.Color ?? string.Empty,
            row.Material ?? string.Empty,
            row.Owner ?? string.Empty,
            row.IsFifo,
            row.IsLot,
            row.HasAssetNumber,
            hasSerials,
            row.IsWarehouseBox,
            row.IsActive);
    }

    private TId? SameClient<TEntity, TId>(
        Dictionary<int, TEntity> map,
        int legacyId,
        WmsClientId client,
        Func<TEntity, WmsClientId> clientOf,
        Func<TEntity, TId> idOf,
        int rowId)
        where TId : struct
    {
        if (legacyId <= 0)
        {
            return null;
        }

        if (!map.TryGetValue(legacyId, out var entity))
        {
            Run.Findings.Missing("Stamm", "Gruppe, Kategorie oder Hersteller", OrderImportRun.TakenWithout, legacyId, WmsItemRow.IdColumn, rowId);
            return null;
        }

        if (clientOf(entity) != client)
        {
            Run.Findings.Add(ForeignMaster, WmsItemRow.IdColumn, rowId);
            return null;
        }

        return idOf(entity);
    }

    /// <summary>Ohne Regel bzw. abgeleitet (Entwurf 7.5): Werte ≠ 0 zählt der Bericht.</summary>
    private void CountUnmapped(WmsItemRow row)
    {
        if (row.LegacyType != 0)
        {
            Report.Count("tblItem.intType ≠ 0 (ohne Regel; nicht übernommen)");
        }

        if (row.QuantityTotal != 0 || row.QuantityAtCustomer != 0 || row.QuantityReserved != 0)
        {
            Report.Count("tblItem.decQtyTotal/-AtCustomer/-Reserved ≠ 0 (abgeleitet; nicht übernommen)");
        }
    }
}

/// <summary>Ein in Helios geänderter Kundenartikel mit leerem Hersteller und der Hersteller, den er erhält (WR-10, WU2).</summary>
internal readonly record struct WmsManufacturerFill(WmsItemId Item, WmsManufacturerId Manufacturer);
