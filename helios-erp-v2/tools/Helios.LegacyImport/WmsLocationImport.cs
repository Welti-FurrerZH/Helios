using System.Text.Json;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Zeile von <c>WMS_tblWarehouseMapping.json</c> (Arten 1 bis 4 bzw. 7) mit Herkunft.</summary>
public sealed record WmsMappingRow : WmsLegacyRow
{
    public const string IdColumn = "intMappingID";

    public int ParentId { get; init; }

    public int ElementId { get; init; }

    public int Type { get; init; }

    public static WmsMappingRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        ParentId = OrderJson.Int(row, "intParentID"),
        ElementId = OrderJson.Key(row, "intElementID"),
        Type = OrderJson.Int(row, "intType"),
    };
}

/// <summary>
/// Übernimmt den Baum des WMS (Befehl <c>wms-locations</c>; Entwurf 3.7, 7.3): <c>tblWarehouseMapping</c> der Arten
/// 1 bis 4 mit den Stammzeilen wird <c>storage_locations</c> unter je einem neuen Lagerhaus (Bereich
/// <c>--department-number</c>, Vorgabe 301; Kennzeichen «WMS-Lagerhaus»). Kürzel, Masse und Paletten über
/// <c>SetWmsAttributes</c>; Zuordnung «location» (Mapping-Id) in <c>wms_legacy_keys</c>, weil die alten Schlüssel
/// des WMS mit denen des ERP zusammenfallen (E-4).
/// </summary>
public static class WmsLocationImport
{
    public const string Command = "wms-locations";

    public const string MappingFile = "WMS_tblWarehouseMapping.json";

    public static readonly IReadOnlyDictionary<StorageLocationKind, (string File, Func<JsonElement, WmsLocationMasterRow> Parse)> MasterFiles =
        new Dictionary<StorageLocationKind, (string, Func<JsonElement, WmsLocationMasterRow>)>
        {
            [StorageLocationKind.Warehouse] = ("WMS_tblWarehouse.json", WmsLocationMasterRow.ParseWarehouse),
            [StorageLocationKind.Floor] = ("WMS_tblWarehouseFloor.json", WmsLocationMasterRow.ParseFloor),
            [StorageLocationKind.Rack] = ("WMS_tblWarehouseRack.json", WmsLocationMasterRow.ParseRack),
            [StorageLocationKind.Bin] = ("WMS_tblWarehouseBin.json", WmsLocationMasterRow.ParseBin),
        };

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
        var mappingPath = OrderImportRunner.RequireFile(exportDirectory, MappingFile);
        var masterPaths = MasterFiles.ToDictionary(entry => entry.Key, entry => OrderImportRunner.RequireFile(exportDirectory, entry.Value.File));
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblWarehouse, tblWarehouseFloor, tblWarehouseRack, tblWarehouseBin, tblWarehouseMapping (Arten 1 bis 4) des WMS",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var keys = new WmsKeyBook(WmsLegacyEntities.Location, await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Location, cancellationToken));
        var department = (await WmsImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken))
            .FirstOrDefault(entry => entry.Number == options.DepartmentNumber && !entry.IsDeleted);
        var flow = new WmsLocationImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            DepartmentId = department?.Id,
            Keys = keys,
            Locations = (await WarehouseImportLookups.TrackedLocationsAsync(warehouse, tenantId, cancellationToken)).ToDictionary(location => location.Id.Value),
            Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            Countries = await OrderImportLookups.CountriesAsync(services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken),
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await WmsImportLookups.StageKeysAsync(warehouse, tenantId, keys, token);
                await warehouse.SaveChangesAsync(token);
                keys.Saved();
            },
        };

        await flow.RunAsync(mappingPath, masterPaths, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-locations</c> ohne Datenbank.</summary>
internal sealed class WmsLocationImportFlow
{
    public const string MasterMissing = "Stammzeile (intElementID) fehlt; Ort nicht übernommen";

    public const string ParentMissing = "übergeordnete Zuordnung (intParentID) nicht übernommen; Ort nicht übernommen";

    public const string DepartmentMissing = "Bereich der Vorgabe (--department-number) fehlt; Lagerhaus ohne Bereich übernommen";

    public const string AbbreviationRejected = "Kürzel nach WR-31 nicht zulässig (Bindestrich an Lagerhaus, Stockwerk oder Gestell, oder zu lang); ohne Kürzel übernommen";

    public const string MeasuresRejected = "Masse oder Paletten ungültig (negativ, zu gross oder mehr als 2 Nachkommastellen); ungültige Werte leer übernommen";

    public const string AttributesRejected = "Kürzel, Masse und Paletten von der Regel abgelehnt; ohne diese übernommen";

    public required OrderImportRun Run { get; init; }

    public required Guid? DepartmentId { get; init; }

    public required WmsKeyBook Keys { get; init; }

    /// <summary>Alle Orte des Mandanten nach Id (verfolgt).</summary>
    public required Dictionary<Guid, StorageLocation> Locations { get; init; }

    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    public required IReadOnlyDictionary<int, Guid> Countries { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string mappingPath, IReadOnlyDictionary<StorageLocationKind, string> masterPaths, CancellationToken cancellationToken)
    {
        var mappings = await WmsImportSource.ReadAllAsync(mappingPath, WmsMappingRow.Parse, WmsImportSource.WmsDatabase, false, cancellationToken);
        var masters = new Dictionary<StorageLocationKind, Dictionary<int, WmsLocationMasterRow>>();
        foreach (var (kind, path) in masterPaths)
        {
            var rows = await WmsImportSource.ReadAllAsync(path, WmsLocationImport.MasterFiles[kind].Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
            masters[kind] = rows.GroupBy(row => row.Id).ToDictionary(group => group.Key, group => group.First());
        }

        if (DepartmentId is null)
        {
            Report.Issues.Add(DepartmentMissing);
        }

        var added = new List<object>();
        foreach (var row in mappings.OrderBy(row => row.Type).ThenBy(row => row.Id))
        {
            Import(row, masters, added);
        }

        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    private void Import(WmsMappingRow row, Dictionary<StorageLocationKind, Dictionary<int, WmsLocationMasterRow>> masters, List<object> added)
    {
        Report.SourceRows++;
        if (!Run.BelongsToCompany(row))
        {
            Report.OtherCompany++;
            return;
        }

        if (WarehouseLegacyValues.LocationKind(row.Type) is not { } kind || kind > StorageLocationKind.Bin)
        {
            Report.Count("Zuordnungen anderer Arten (nur 1 bis 4)");
            return;
        }

        if (!masters[kind].TryGetValue(row.ElementId, out var master))
        {
            Run.Findings.Add(MasterMissing, WmsMappingRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }

        var deleted = row.IsDeleted || master.IsDeleted;
        if (Keys.TryGet(row.Id, out var knownId) && Locations.TryGetValue(knownId, out var known))
        {
            SyncDeleted(known, deleted, row);
            ApplyWmsAttributes(known, kind, master, row.Id);
            Report.Unchanged++;
            return;
        }

        StorageLocation? parent = null;
        if (kind != StorageLocationKind.Warehouse
            && !(Keys.TryGet(row.ParentId, out var parentId) && Locations.TryGetValue(parentId, out parent)))
        {
            if (deleted)
            {
                Report.SkippedDeleted++;
                return;
            }

            Run.Findings.Add(ParentMissing, WmsMappingRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }

        var data = new StorageLocationData
        {
            Name = Truncate(FirstText(master.Name, master.Abbreviation) ?? $"{master.Table} {master.Id}"),
            VolumeM3 = Math.Max(0m, master.Volume),
            DepartmentId = kind == StorageLocationKind.Warehouse ? DepartmentId : null,
            CustomerId = Run.Reference(Customers, master.CustomerId, "intCustomerID", "Kunde", master.IdColumn, master.Id, true),
            Street1 = master.Street1 ?? string.Empty,
            Street2 = master.Street2 ?? string.Empty,
            PostalCode = master.PostalCode ?? string.Empty,
            City = master.City ?? string.Empty,
            CountryId = Run.Reference(Countries, master.CountryId, "intCountryID", "Land", master.IdColumn, master.Id, true),
            Phone = master.Phone ?? string.Empty,
            Fax = master.Fax ?? string.Empty,
            IsRepair = master.IsRepair,
            IsBonded = master.IsBonded,
            IsFreeZone = master.IsFreeZone,
            IsReserved = master.IsReserved,
        };
        try
        {
            var location = StorageLocation.Create(StorageLocationId.New(), kind, parent, data, creatorDepartmentId: null);
            Run.Stamp(location, row.Stamp);
            ApplyWmsAttributes(location, kind, master, row.Id);
            if (deleted)
            {
                location.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
                Report.Count("Orte gelöscht übernommen (Zuordnung oder Stammzeile gelöscht)");
            }

            Locations[location.Id.Value] = location;
            Keys.Set(row.Id, location.Id.Value);
            added.Add(location);
            Report.Imported++;
            Report.Count($"Orte der Art {(int)kind} übernommen");
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", WmsMappingRow.IdColumn, row.Id);
            Report.Failed++;
        }
    }

    private void SyncDeleted(StorageLocation location, bool deleted, WmsMappingRow row)
    {
        if (deleted && !location.IsDeleted)
        {
            location.MarkDeleted(Run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
            Report.MarkedDeleted++;
        }
        else if (!deleted && location.IsDeleted)
        {
            location.RestoreDeleted();
            Report.Count("Orte wiederhergestellt (im Altsystem nicht mehr gelöscht)");
        }
    }

    /// <summary>
    /// Kürzel, Masse und Paletten (WR-31); bricht nie ab: zuerst alles, dann ohne Kürzel, ungültige Masse und Paletten
    /// werden leer (je ein Befund), zuletzt ohne alle Angaben.
    /// </summary>
    private void ApplyWmsAttributes(StorageLocation location, StorageLocationKind kind, WmsLocationMasterRow master, int mappingId)
    {
        var isBin = kind == StorageLocationKind.Bin;
        var isWarehouse = kind == StorageLocationKind.Warehouse;
        var abbreviation = master.Abbreviation ?? string.Empty;
        var (length, width, height) = isBin ? (master.LengthCm, master.WidthCm, master.HeightCm) : (null, null, null);
        var pallets = kind == StorageLocationKind.Rack ? master.PalletCapacity : null;
        if (TrySet(location, abbreviation, length, width, height, pallets, isWarehouse))
        {
            return;
        }

        if (TrySet(location, string.Empty, length, width, height, pallets, isWarehouse))
        {
            Run.Findings.Add(AbbreviationRejected, WmsMappingRow.IdColumn, mappingId);
            return;
        }

        var (validLength, validWidth, validHeight) = (ValidMeasure(length), ValidMeasure(width), ValidMeasure(height));
        var validPallets = pallets is >= 0 ? pallets : null;
        Run.Findings.Add(MeasuresRejected, WmsMappingRow.IdColumn, mappingId);
        if (TrySet(location, abbreviation, validLength, validWidth, validHeight, validPallets, isWarehouse))
        {
            return;
        }

        if (TrySet(location, string.Empty, validLength, validWidth, validHeight, validPallets, isWarehouse))
        {
            Run.Findings.Add(AbbreviationRejected, WmsMappingRow.IdColumn, mappingId);
            return;
        }

        if (!TrySet(location, string.Empty, null, null, null, null, isWarehouse))
        {
            TrySet(location, string.Empty, null, null, null, null, false);
        }

        Run.Findings.Add(AttributesRejected, WmsMappingRow.IdColumn, mappingId);
    }

    private static bool TrySet(StorageLocation location, string abbreviation, decimal? length, decimal? width, decimal? height, int? pallets, bool isWarehouse)
    {
        try
        {
            location.SetWmsAttributes(abbreviation, length, width, height, pallets, isWarehouse);
            return true;
        }
        catch (BusinessRuleViolationException)
        {
            return false;
        }
    }

    /// <summary>Mass, das <c>decimal(10,2)</c> fasst (0 bis 99'999'999.99, 2 Nachkommastellen); sonst leer.</summary>
    internal static decimal? ValidMeasure(decimal? value) =>
        value is { } measure && measure >= 0m && measure <= WmsValues.MaxMeasure && decimal.Round(measure, WmsValues.Scale) == measure ? measure : null;

    private static string? FirstText(params string?[] values) => values.Select(value => value?.Trim()).FirstOrDefault(value => !string.IsNullOrEmpty(value));

    private static string Truncate(string value) =>
        value.Length <= Helios.Modules.Warehouse.Domain.Rules.WarehouseValues.LocationNameMaxLength
            ? value
            : value[..Helios.Modules.Warehouse.Domain.Rules.WarehouseValues.LocationNameMaxLength];
}
