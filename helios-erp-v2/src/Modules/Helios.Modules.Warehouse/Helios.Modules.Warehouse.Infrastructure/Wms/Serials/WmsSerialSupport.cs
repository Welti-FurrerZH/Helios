using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

/// <summary>Momentaufnahme einer Seriennummer (ohne Journal, ohne Verfolgung).</summary>
internal sealed record WmsSerialProjection(
    SerialNumberId Id,
    DataOrigin Origin,
    SerialKind Kind,
    string Number,
    Guid ItemId,
    WmsClientId? ClientId,
    SerialState State,
    StorageLocationId? LocationId,
    Guid? OrderLineId,
    Guid? OrderPositionId,
    bool IsPrinted);

/// <summary>Die Angaben eines Kundenartikels, die WL anzeigt.</summary>
internal sealed record WmsItemFacts(
    Guid ItemId,
    Guid ClientId,
    string Number,
    string Name,
    string? TranslationsJson,
    bool HasSerialNumbers,
    Guid? GroupId,
    string Color,
    string Material,
    decimal Length,
    decimal Width,
    decimal Height)
{
    /// <summary>Bezeichnung in der Sprache (Übersetzung, sonst Deutsch).</summary>
    public string NameIn(string language) => WmsTranslations.Pick(TranslationsJson, language, "Name", Name);
}

/// <summary>Gemeinsame Abfragen der Leser von WL.</summary>
internal static class WmsSerialSupport
{
    /// <summary>Ids je Abfrage.</summary>
    public const int ChunkSize = 500;

    /// <summary>Projektion der Seriennummern (Spalten der Zeile, kein Journal).</summary>
    public static IQueryable<WmsSerialProjection> Project(IQueryable<SerialNumber> query) =>
        query.Select(serial => new WmsSerialProjection(
            serial.Id,
            serial.Origin,
            serial.Kind,
            serial.Number,
            serial.ItemId,
            serial.ClientId,
            serial.State,
            serial.LocationId,
            serial.OrderLineId,
            serial.OrderPositionId,
            serial.IsPrinted));

    /// <summary>Die Kundenartikel (auch gelöschte, damit alte Seriennummern ihren Artikel zeigen), in Blöcken.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsItemFacts>> ItemsAsync(
        WarehouseDbContext context,
        IEnumerable<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsItemFacts>();
        var tenantId = context.CurrentTenantId;
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var ids = chunk.Select(WmsItemId.From).ToList();
            var rows = await context.Set<WmsItem>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(item => item.TenantId == tenantId && ids.Contains(item.Id))
                .Select(item => new
                {
                    item.Id,
                    item.ClientId,
                    item.Number,
                    item.Name,
                    item.TranslationsJson,
                    item.HasSerialNumbers,
                    item.GroupId,
                    item.Color,
                    item.Material,
                    item.Length,
                    item.Width,
                    item.Height,
                })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.Id.Value] = new WmsItemFacts(
                    row.Id.Value,
                    row.ClientId.Value,
                    row.Number,
                    row.Name,
                    row.TranslationsJson,
                    row.HasSerialNumbers,
                    row.GroupId?.Value,
                    row.Color,
                    row.Material,
                    row.Length,
                    row.Width,
                    row.Height);
            }
        }

        return result;
    }

    /// <summary>Namen der Lagerkunden (auch gelöschte), in Blöcken.</summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> ClientNamesAsync(
        WarehouseDbContext context,
        IEnumerable<Guid> clientIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, string>();
        var tenantId = context.CurrentTenantId;
        foreach (var chunk in clientIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var ids = chunk.Select(WmsClientId.From).ToList();
            var rows = await context.Set<WmsClient>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(client => client.TenantId == tenantId && ids.Contains(client.Id))
                .Select(client => new { client.Id, client.Name })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.Id.Value] = row.Name;
            }
        }

        return result;
    }

    /// <summary>Die Kundenartikel mit mindestens einem Bild, in Blöcken.</summary>
    public static async Task<IReadOnlySet<Guid>> ItemsWithPictureAsync(
        WarehouseDbContext context,
        IEnumerable<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        var result = new HashSet<Guid>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            var ids = chunk.Select(WmsItemId.From).ToList();
            var found = await context.Set<WmsItemPicture>()
                .AsNoTracking()
                .Where(picture => ids.Contains(picture.ItemId))
                .Select(picture => picture.ItemId)
                .Distinct()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.UnionWith(found.Select(id => id.Value));
        }

        return result;
    }

    /// <summary>Ein Mass über 0, sonst leer (0 = nicht erfasst).</summary>
    public static decimal? Positive(decimal value) => value > 0m ? value : null;

    /// <summary>Platzcodes (bzw. Pfade) der Orte.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsLocationCodeInfo>> CodesAsync(
        IWmsLocationCodes codes,
        IEnumerable<Guid> locationIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsLocationCodeInfo>();
        foreach (var chunk in locationIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            foreach (var (id, info) in await codes.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[id] = info;
            }
        }

        return result;
    }

    /// <summary>Zeilen der Anzeige mit Artikel, Zustandstext und Platzcode.</summary>
    public static async Task<IReadOnlyList<WmsSerialRowDto>> ToRowsAsync(
        WarehouseDbContext context,
        IWmsLocationCodes codes,
        IReadOnlyList<WmsSerialProjection> serials,
        string language,
        CancellationToken cancellationToken)
    {
        if (serials.Count == 0)
        {
            return [];
        }

        var items = await ItemsAsync(context, serials.Select(serial => serial.ItemId), cancellationToken).ConfigureAwait(false);
        var locations = await CodesAsync(codes, serials.Where(serial => serial.LocationId is not null).Select(serial => serial.LocationId!.Value.Value), cancellationToken)
            .ConfigureAwait(false);
        return serials.Select(serial => ToRow(serial, items, locations, language)).ToList();
    }

    /// <summary>Eine Zeile der Anzeige.</summary>
    public static WmsSerialRowDto ToRow(
        WmsSerialProjection serial,
        IReadOnlyDictionary<Guid, WmsItemFacts> items,
        IReadOnlyDictionary<Guid, WmsLocationCodeInfo> locations,
        string language)
    {
        var item = items.GetValueOrDefault(serial.ItemId);
        var locationId = serial.LocationId?.Value;
        return new WmsSerialRowDto(
            serial.Id.Value,
            serial.Origin,
            serial.Kind,
            serial.Number,
            serial.ItemId,
            item?.Number ?? string.Empty,
            item?.NameIn(language) ?? string.Empty,
            serial.ClientId?.Value ?? item?.ClientId,
            serial.State,
            serial.Kind == SerialKind.ItemCode ? string.Empty : SerialStateRules.Text(serial.State, language),
            locationId,
            locationId is { } id && locations.TryGetValue(id, out var info) ? info.Display : string.Empty,
            serial.OrderLineId,
            serial.OrderPositionId,
            serial.IsPrinted);
    }
}
