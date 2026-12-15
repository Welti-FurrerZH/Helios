using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Kundenartikel nach Id (Katalog-Dekorator, Buchungen, vorgeschaltete Schritte von WH). Auch gelöschte Kundenartikel,
// damit alte Bewegungen ihren Namen behalten; der Mandant wird ausdrücklich geprüft.
internal sealed class WmsItemReader(WarehouseDbContext context) : IWmsItemReader
{
    public async Task<IReadOnlyList<WmsItemSummary>> GetManyAsync(IReadOnlyCollection<Guid> ids, string language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var tenantId = context.CurrentTenantId;
        var wanted = ids.Where(id => id != Guid.Empty).Select(WmsItemId.From).ToList();
        if (wanted.Count == 0 || tenantId == Guid.Empty)
        {
            return [];
        }

        var items = new List<WmsItem>();
        foreach (var chunk in WmsModelBuilding.InChunks(wanted))
        {
            items.AddRange(await context.Set<WmsItem>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.TenantId == tenantId && chunk.Contains(item.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        var groupIds = items.Select(item => item.GroupId).OfType<WmsItemGroupId>().Distinct().ToList();
        var groups = new Dictionary<WmsItemGroupId, (int TypeNumber, bool IsAccessories)>();
        foreach (var chunk in WmsModelBuilding.InChunks(groupIds))
        {
            var rows = await context.Set<WmsItemGroup>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(group => group.TenantId == tenantId && chunk.Contains(group.Id))
                .Select(group => new { group.Id, group.TypeNumber, group.IsAccessories })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                groups[row.Id] = (row.TypeNumber, row.IsAccessories);
            }
        }

        return items.Select(item => Summary(item, language, groups)).ToList();
    }

    internal static WmsItemSummary Summary(
        WmsItem item,
        string language,
        IReadOnlyDictionary<WmsItemGroupId, (int TypeNumber, bool IsAccessories)> groups)
    {
        var group = item.GroupId is { } groupId && groups.TryGetValue(groupId, out var found)
            ? found
            : (TypeNumber: WmsItemGroup.DefaultTypeNumber, IsAccessories: false);
        return new WmsItemSummary(
            item.Id.Value,
            item.ClientId.Value,
            item.Number,
            WmsTranslations.Pick(item.TranslationsJson, language, "Name", item.Name),
            item.HasSerialNumbers,
            item.GroupId?.Value,
            item.CategoryId?.Value,
            group.TypeNumber,
            group.IsAccessories,
            item.HasAssetNumber,
            item.IsWarehouseBox,
            item.IsActive,
            item.IsDeleted);
    }
}

// Platzcodes Lager-Geschoss-Regal-Fach über die Kürzel (WR-33); Ebene für Ebene über den Index
// (tenant_id, parent_id, abbreviation) unter nicht gelöschten Orten mit Kürzel. Gross- und Kleinschreibung zählen
// nicht: Das Original vergleicht in SQL Server mit einer Sortierung ohne Gross-/Kleinschreibung
// (usp_WMS_SD_WARE_SaveMoveIn.sql:135-147), und die Eindeutigkeit unter Geschwistern (WR-32) prüft WL ebenso.
// Gespeichert bleibt das Kürzel wie erfasst.
internal sealed class WmsLocationReader(WarehouseDbContext context) : IWmsLocationReader
{
    /// <summary>Höchstens so viele Codes je Aufruf.</summary>
    public const int MaxCodes = 500;

    /// <summary>Höchstens so viele Orte je Ebene.</summary>
    public const int MaxRowsPerLevel = 50_000;

    internal sealed record LocationRow(StorageLocationId Id, StorageLocationId? ParentId, string Abbreviation);

    /// <summary>Vergleichsschlüssel eines Kürzels (wie <c>upper()</c> in PostgreSQL).</summary>
    internal static string Key(string abbreviation) => abbreviation.ToUpperInvariant();

    public async Task<IReadOnlyList<WmsBinRef>> ResolveCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        if (codes.Count > MaxCodes)
        {
            throw new ArgumentException($"Höchstens {MaxCodes} Platzcodes je Aufruf.", nameof(codes));
        }

        var parsed = codes
            .Select(code =>
            {
                var text = (code ?? string.Empty).Trim();
                var ok = WmsLocationCode.TryParse(text, out var parts);
                return (Code: text, Ok: ok, Parts: parts);
            })
            .ToList();
        var valid = parsed.Where(entry => entry.Ok).Select(entry => entry.Parts).ToList();
        if (valid.Count == 0)
        {
            return parsed.Select(entry => new WmsBinRef(entry.Code, null, WmsRuleNames.LocationCodeInvalid)).ToList();
        }

        var warehouses = await LevelAsync(null, StorageLocationKind.Warehouse, valid.Select(parts => parts.Warehouse), cancellationToken).ConfigureAwait(false);
        var floors = await LevelAsync(warehouses, StorageLocationKind.Floor, valid.Select(parts => parts.Floor), cancellationToken).ConfigureAwait(false);
        var racks = await LevelAsync(floors, StorageLocationKind.Rack, valid.Select(parts => parts.Rack), cancellationToken).ConfigureAwait(false);
        var bins = await LevelAsync(racks, StorageLocationKind.Bin, valid.Select(parts => parts.Bin), cancellationToken).ConfigureAwait(false);

        return parsed.Select(entry => entry.Ok ? Resolve(entry.Code, entry.Parts, warehouses, floors, racks, bins) : new WmsBinRef(entry.Code, null, WmsRuleNames.LocationCodeInvalid)).ToList();
    }

    /// <summary>Löst einen gültigen Code über die gelesenen Ebenen auf (ohne Rücksicht auf Gross- und Kleinschreibung).</summary>
    internal static WmsBinRef Resolve(
        string code,
        WmsLocationCodeParts parts,
        IReadOnlyList<LocationRow> warehouses,
        IReadOnlyList<LocationRow> floors,
        IReadOnlyList<LocationRow> racks,
        IReadOnlyList<LocationRow> bins)
    {
        var warehouse = Key(parts.Warehouse);
        var level = warehouses.Where(row => Key(row.Abbreviation) == warehouse).Select(row => row.Id).ToHashSet();
        level = Children(floors, level, parts.Floor);
        level = Children(racks, level, parts.Rack);
        level = Children(bins, level, parts.Bin);
        return level.Count switch
        {
            1 => new WmsBinRef(code, level.Single(), null),
            0 => new WmsBinRef(code, null, WmsRuleNames.LocationUnknown),
            _ => new WmsBinRef(code, null, WmsRuleNames.LocationAmbiguous),
        };
    }

    private static HashSet<StorageLocationId> Children(IReadOnlyList<LocationRow> rows, HashSet<StorageLocationId> parents, string abbreviation)
    {
        var key = Key(abbreviation);
        return rows.Where(row => row.ParentId is { } parent && parents.Contains(parent) && Key(row.Abbreviation) == key)
            .Select(row => row.Id)
            .ToHashSet();
    }

    private async Task<IReadOnlyList<LocationRow>> LevelAsync(
        IReadOnlyList<LocationRow>? parents,
        StorageLocationKind kind,
        IEnumerable<string> abbreviations,
        CancellationToken cancellationToken)
    {
        var exact = abbreviations.Where(text => text.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var wanted = exact.Select(Key).Distinct(StringComparer.Ordinal).ToArray();
        if (wanted.Length == 0 || parents is { Count: 0 })
        {
            return [];
        }

        // «abbreviation <> ''» entspricht dem Filter des Index; upper() vergleicht wie das Original ohne Gross- und
        // Kleinschreibung (Mandant und «nicht gelöscht» setzt der Abfragefilter). Der genaue Vergleich daneben hält
        // gleich geschriebene Kürzel auch bei einer Datenbank ohne ICU-Sortierung (upper() dort nur für ASCII) auffindbar;
        // die Auswahl im Speicher (Resolve) vergleicht danach einheitlich über Key.
        var locations = context.Set<StorageLocation>()
            .AsNoTracking()
            .Where(location => location.Abbreviation != string.Empty
                && (exact.Contains(location.Abbreviation) || wanted.Contains(location.Abbreviation.ToUpper())));
        if (parents is null)
        {
            return await locations
                .Where(location => location.ParentId == null && location.Kind == kind)
                .Select(location => new LocationRow(location.Id, location.ParentId, location.Abbreviation))
                .Take(MaxRowsPerLevel)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        var result = new List<LocationRow>();
        foreach (var chunk in StockModelBuilding.InChunks(parents.Select(parent => (StorageLocationId?)parent.Id)))
        {
            result.AddRange(await locations
                .Where(location => chunk.Contains(location.ParentId) && location.Kind == kind)
                .Select(location => new LocationRow(location.Id, location.ParentId, location.Abbreviation))
                .Take(MaxRowsPerLevel)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return result;
    }
}

// Etikettennummern der Seriennummern (WR-25) über den Zähler des Lagers.
internal sealed class WmsSerialLabelCounter(WarehouseCounterStore store) : IWmsCounter
{
    public async Task<IReadOnlyList<string>> ReserveSerialLabelsAsync(int clientNumber, int count, CancellationToken cancellationToken)
    {
        if (count < 1 || count > WmsCounterKeys.MaxSerialLabels)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.SerialLabelCount,
                $"Es werden 1 bis {WmsCounterKeys.MaxSerialLabels} Etikettennummern auf einmal vergeben.");
        }

        if (clientNumber <= 0 || clientNumber > SerialLabelNumber.MaxPart)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.SerialLabelOverflow,
                "Die Nummer des Lagerkunden passt nicht in acht Stellen.");
        }

        var first = await store.ReserveAsync(WmsCounterKeys.SerialLabel(clientNumber), 0, count, cancellationToken).ConfigureAwait(false);
        return Enumerable.Range(0, count)
            .Select(offset => SerialLabelNumber.Format(clientNumber, first + offset))
            .ToList();
    }
}

// Ablage der Dateien in wms_files (Vorgabe, A-WK-07). Speichert nicht: der Befehl speichert.
internal sealed class DatabaseWmsFileStore(WarehouseDbContext context) : IWmsFileStore
{
    public Task<WmsFileId> PutAsync(byte[] content, string contentType, CancellationToken cancellationToken)
    {
        var file = WmsFile.Create(WmsFileId.New(), content, contentType);
        context.Set<WmsFile>().Add(file);
        return Task.FromResult(file.Id);
    }

    public async Task<(byte[] Content, string ContentType)?> GetAsync(WmsFileId id, CancellationToken cancellationToken)
    {
        var local = context.Set<WmsFile>().Local.FirstOrDefault(file => file.Id == id);
        if (local is not null)
        {
            return (local.Content, local.ContentType);
        }

        var row = await context.Set<WmsFile>()
            .AsNoTracking()
            .Where(file => file.Id == id)
            .Select(file => new { file.Content, file.ContentType })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : (row.Content, row.ContentType);
    }
}
