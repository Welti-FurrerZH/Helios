using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

// Leser der Seriennummern (Paket WL; Entwurf «WMS-Kern» 6.6, 8.5). Ohne Verfolgung (ausser «gedruckt»), begrenzt,
// nur Herkunft WMS (2). Indizes von serial_numbers (SerialNumberConfiguration, WK): (tenant_id, origin, number),
// (tenant_id, item_id), (tenant_id, client_id, state), (location_id); Journal (serial_number_id, created_at).
// Noch nicht im Modell (Bericht WL an den Koordinator): (tenant_id, order_line_id) für ListByLinesAsync und
// (tenant_id, origin, number text_pattern_ops) für die Suche nach dem Anfang der Nummer.

/// <summary>Vertrag für die Teile 2 bis 5: Listen, Suche, Etiketten, «gedruckt».</summary>
internal sealed class WmsSerialReader(WarehouseDbContext context, IWmsLocationCodes codes, ISerialNumberRepository serials) : IWmsSerialReader
{
    /// <summary>Höchstens so viele Treffer liefert die Suche nach dem Anfang.</summary>
    public const int MaxSearch = 200;

    /// <summary>Höchstens so viele Seriennummern liefert die Liste je Zeilen-Block.</summary>
    public const int MaxPerLineChunk = 10_000;

    /// <inheritdoc />
    public async Task<PagedResult<WmsSerialRowDto>> ListByItemAsync(Guid itemId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var size = Math.Clamp(pageSize, 1, WmsSerialLimits.MaxPageSize);
        var number = Math.Max(1, page);
        var query = Wms(context).Where(serial => serial.ItemId == itemId);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var found = await WmsSerialSupport.Project(query.OrderBy(serial => serial.Number).ThenBy(serial => serial.Id).Skip((number - 1) * size).Take(size))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var rows = await WmsSerialSupport.ToRowsAsync(context, codes, found, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        return PagedResult<WmsSerialRowDto>.Create(rows, number, size, total);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsSerialRowDto>> SearchAsync(string prefix, int take, CancellationToken cancellationToken)
    {
        var text = WmsValues.Clean(prefix);
        if (text.Length == 0)
        {
            return [];
        }

        var found = await WmsSerialSupport.Project(Prefix(context, text).OrderBy(serial => serial.Number).Take(Math.Clamp(take, 1, MaxSearch)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return await WmsSerialSupport.ToRowsAsync(context, codes, found, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsSerialRowDto>> ListByLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var found = new List<WmsSerialProjection>();
        foreach (var chunk in lineIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsSerialSupport.ChunkSize))
        {
            found.AddRange(await WmsSerialSupport.Project(ByLines(context, chunk)
                    .OrderBy(serial => serial.Number)
                    .Take(MaxPerLineChunk))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return await WmsSerialSupport.ToRowsAsync(context, codes, found, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsSerialLabelDto>> ListLabelsAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialIds);
        var found = new List<WmsSerialProjection>();
        foreach (var chunk in serialIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsSerialSupport.ChunkSize))
        {
            found.AddRange(await WmsSerialSupport.Project(ByIds(context, chunk))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        var items = await WmsSerialSupport.ItemsAsync(context, found.Select(serial => serial.ItemId), cancellationToken).ConfigureAwait(false);
        var clientIds = found.Select(serial => serial.ClientId?.Value ?? items.GetValueOrDefault(serial.ItemId)?.ClientId ?? Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(WmsClientId.From)
            .ToList();
        var tenantId = context.CurrentTenantId;
        var clients = clientIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await context.Set<WmsClient>()
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    .Where(client => client.TenantId == tenantId && clientIds.Contains(client.Id))
                    .Select(client => new { client.Id, client.Abbreviation })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false))
                .ToDictionary(client => client.Id.Value, client => client.Abbreviation);
        return found
            .Select(serial =>
            {
                var item = items.GetValueOrDefault(serial.ItemId);
                var clientId = serial.ClientId?.Value ?? item?.ClientId ?? Guid.Empty;
                return new WmsSerialLabelDto(
                    serial.Id.Value,
                    serial.Number,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    clients.GetValueOrDefault(clientId) ?? string.Empty,
                    serial.IsPrinted);
            })
            .ToList();
    }

    /// <inheritdoc />
    public async Task<int> MarkPrintedAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialIds);
        var changed = 0;
        foreach (var chunk in serialIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsSerialSupport.ChunkSize))
        {
            foreach (var serial in await serials.GetManyAsync(chunk.Select(SerialNumberId.From).ToList(), cancellationToken).ConfigureAwait(false))
            {
                // Nur Etiketten des WMS; Seriennummern des ERP (Mietmaterial) bleiben unberührt.
                if (serial.Origin != DataOrigin.Wms || serial.IsPrinted)
                {
                    continue;
                }

                serial.MarkPrinted();
                serials.Update(serial);
                changed++;
            }
        }

        return changed;
    }

    /// <summary>Seriennummern und Artikelcodes der Herkunft WMS.</summary>
    internal static IQueryable<SerialNumber> Wms(WarehouseDbContext context) =>
        context.Set<SerialNumber>().AsNoTracking().Where(serial => serial.Origin == DataOrigin.Wms);

    /// <summary>Seriennummern und Artikelcodes der Herkunft WMS zu den Ids (ein Block, Primärschlüssel).</summary>
    internal static IQueryable<SerialNumber> ByIds(WarehouseDbContext context, IReadOnlyCollection<Guid> serialIds)
    {
        var ids = serialIds.Select(SerialNumberId.From).ToList();
        return Wms(context).Where(serial => ids.Contains(serial.Id));
    }

    /// <summary>
    /// Suche nach dem Anfang der Nummer (<c>LIKE 'x%'</c>). Den Index dafür braucht es mit <c>text_pattern_ops</c>
    /// (Datenbank-Sortierfolge ungleich C); er fehlt noch im Modell (Bericht WL).
    /// </summary>
    internal static IQueryable<SerialNumber> Prefix(WarehouseDbContext context, string prefix) =>
        Wms(context).Where(serial => serial.Number.StartsWith(prefix));

    /// <summary>
    /// Seriennummern der Kundenartikel-Zeilen (ein Block). Braucht den Index <c>(tenant_id, order_line_id)</c> mit
    /// Filter <c>order_line_id IS NOT NULL</c>; er fehlt noch im Modell (Bericht WL).
    /// </summary>
    internal static IQueryable<SerialNumber> ByLines(WarehouseDbContext context, IReadOnlyCollection<Guid> lineIds)
    {
        var ids = lineIds.Select(id => (Guid?)id).ToList();
        return Wms(context).Where(serial => ids.Contains(serial.OrderLineId));
    }
}

/// <summary>Leser der Abfragen von WL: Suche, Einzelansicht, «Wo ist…», Kundenartikel für Etiketten und Infoblatt.</summary>
internal sealed class WmsSerialQueries(WarehouseDbContext context, IWmsLocationCodes codes) : IWmsSerialQueries
{
    /// <inheritdoc />
    public async Task<PagedResult<WmsSerialRowDto>> SearchAsync(
        SerialSearch criteria,
        IReadOnlySet<Guid>? clientIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var size = Math.Clamp(pageSize, 1, WmsSerialLimits.MaxPageSize);
        var number = Math.Max(1, page);
        if (clientIds is { Count: 0 })
        {
            return PagedResult<WmsSerialRowDto>.Create([], number, size, 0);
        }

        var query = Filter(context, criteria, clientIds);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var found = await WmsSerialSupport.Project(Page(query, number, size)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var rows = await WmsSerialSupport.ToRowsAsync(context, codes, found, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        return PagedResult<WmsSerialRowDto>.Create(rows, number, size, total);
    }

    /// <inheritdoc />
    public async Task<WmsSerialDetailDto?> GetAsync(Guid id, int maxJournalRows, CancellationToken cancellationToken)
    {
        var serialId = SerialNumberId.From(id);
        var found = await WmsSerialSupport.Project(ById(context, serialId))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (found is null)
        {
            return null;
        }

        var take = Math.Clamp(maxJournalRows, 1, WmsSerialLimits.MaxJournalRows);
        var journal = await Journal(context, serialId, take + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        var truncated = journal.Count > take;
        var kept = truncated ? journal.Take(take).ToList() : journal;
        var locationIds = kept.Where(entry => entry.LocationId is not null).Select(entry => entry.LocationId!.Value.Value);
        if (found.LocationId is { } current)
        {
            locationIds = locationIds.Append(current.Value);
        }

        var locations = await WmsSerialSupport.CodesAsync(codes, locationIds, cancellationToken).ConfigureAwait(false);
        var items = await WmsSerialSupport.ItemsAsync(context, [found.ItemId], cancellationToken).ConfigureAwait(false);
        var row = WmsSerialSupport.ToRow(found, items, locations, WmsValues.DefaultLanguage);
        var entries = kept
            .Select(entry => new WmsSerialJournalDto(
                entry.Id,
                entry.CreatedAt,
                entry.Move,
                entry.State,
                SerialStateRules.Text(entry.State, WmsValues.DefaultLanguage),
                entry.Quantity,
                entry.LocationId?.Value,
                entry.LocationId is { } location && locations.TryGetValue(location.Value, out var info) ? info.Display : string.Empty,
                entry.OrderLineId,
                entry.OrderPositionId,
                entry.RentAccountLineId,
                entry.BookingId,
                entry.AssetNumber,
                entry.Remarks,
                entry.CreatedByName))
            .ToList();
        return new WmsSerialDetailDto(row, entries, truncated);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsSerialRowDto>> FindByNumberAsync(string number, int take, CancellationToken cancellationToken)
    {
        var text = WmsValues.Clean(number);
        if (text.Length == 0)
        {
            return [];
        }

        var found = await WmsSerialSupport.Project(WmsScanLookup.ByNumber(context, text).OrderBy(serial => serial.Kind).Take(Math.Clamp(take, 1, WmsSerialLimits.MaxLocationMatches)))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return await WmsSerialSupport.ToRowsAsync(context, codes, found, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsItemInfoSheetDto>> ListItemSheetsAsync(
        IReadOnlyCollection<Guid> itemIds,
        string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var wanted = itemIds.Where(id => id != Guid.Empty).Distinct().Take(WmsSerialLimits.MaxIds).ToList();
        var items = await WmsSerialSupport.ItemsAsync(context, wanted, cancellationToken).ConfigureAwait(false);
        var clients = await WmsSerialSupport.ClientNamesAsync(context, items.Values.Select(item => item.ClientId), cancellationToken).ConfigureAwait(false);
        var withPicture = await WmsSerialSupport.ItemsWithPictureAsync(context, items.Keys, cancellationToken).ConfigureAwait(false);

        return wanted
            .Where(items.ContainsKey)
            .Select(id => items[id])
            .Select(item => new WmsItemInfoSheetDto(
                item.ItemId,
                item.ClientId,
                item.Number,
                clients.GetValueOrDefault(item.ClientId) ?? string.Empty,
                item.NameIn(language),
                WmsSerialSupport.Positive(item.Length),
                WmsSerialSupport.Positive(item.Width),
                WmsSerialSupport.Positive(item.Height),
                item.Color,
                item.Material,
                withPicture.Contains(item.ItemId)))
            .ToList();
    }

    /// <summary>Die gefilterte Menge (nur Herkunft WMS).</summary>
    internal static IQueryable<SerialNumber> Filter(WarehouseDbContext context, SerialSearch criteria, IReadOnlySet<Guid>? clientIds)
    {
        var query = WmsSerialReader.Wms(context);
        if (criteria.ClientId is { } clientId && clientId != Guid.Empty)
        {
            var client = (WmsClientId?)WmsClientId.From(clientId);
            query = query.Where(serial => serial.ClientId == client);
        }

        if (clientIds is not null)
        {
            var visible = clientIds.Select(id => (WmsClientId?)WmsClientId.From(id)).ToList();
            query = query.Where(serial => visible.Contains(serial.ClientId));
        }

        if (criteria.ItemId is { } itemId && itemId != Guid.Empty)
        {
            query = query.Where(serial => serial.ItemId == itemId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Number))
        {
            var prefix = WmsValues.Clean(criteria.Number);
            query = query.Where(serial => serial.Number.StartsWith(prefix));
        }

        if (criteria.State is { } state)
        {
            query = query.Where(serial => serial.State == state);
        }

        if (criteria.LocationId is { } locationId && locationId != Guid.Empty)
        {
            var location = (StorageLocationId?)StorageLocationId.From(locationId);
            query = query.Where(serial => serial.LocationId == location);
        }

        if (criteria.IsPrinted is { } printed)
        {
            query = query.Where(serial => serial.IsPrinted == printed);
        }

        return query;
    }

    /// <summary>Eine Seriennummer der Herkunft WMS (Seriennummern des ERP zeigt die Einzelansicht nicht).</summary>
    internal static IQueryable<SerialNumber> ById(WarehouseDbContext context, SerialNumberId serialId) =>
        WmsSerialReader.Wms(context).Where(serial => serial.Id == serialId);

    /// <summary>Eine Seite nach Nummer.</summary>
    internal static IQueryable<SerialNumber> Page(IQueryable<SerialNumber> query, int page, int pageSize) =>
        query.OrderBy(serial => serial.Number).ThenBy(serial => serial.Id).Skip((page - 1) * pageSize).Take(pageSize);

    /// <summary>Das Journal einer Seriennummer, neueste zuerst.</summary>
    internal static IQueryable<SerialJournalEntry> Journal(WarehouseDbContext context, SerialNumberId serialId, int take) =>
        context.Set<SerialJournalEntry>()
            .AsNoTracking()
            .Where(entry => entry.SerialNumberId == serialId)
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(take);
}

/// <summary>Abweichungen zwischen Bestand und Seriennummern (WR-97), in Blöcken je 500 Kundenartikel.</summary>
internal sealed class WmsSerialDeviationReader(WarehouseDbContext context) : IWmsSerialDeviationReader
{
    /// <summary>Höchstens so viele Kundenartikel mit Seriennummern prüft ein Aufruf.</summary>
    public const int MaxItems = 100_000;

    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialStockDeviationRow>> ListAsync(Guid? clientId, int maxRows, CancellationToken cancellationToken)
    {
        var items = await SerialItems(context, clientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (items.Count > MaxItems)
        {
            throw new InvalidOperationException($"Mehr als {MaxItems} Kundenartikel mit Seriennummern; bitte je Lagerkunde prüfen.");
        }

        // Nach Artikelnummer wie die Liste (SerialDeviationSupport): Bricht der Leser nach maxRows ab, sind die gelesenen
        // Kundenartikel die ersten der Reihenfolge und vollständig (WR-97: die ersten 2'000 über alle Abweichungen).
        var facts = ScanOrder(items).Select(item => new SerialItemFact(item.Id.Value, item.ClientId.Value, item.Number, item.Name, true)).ToList();
        var result = new List<SerialStockDeviationRow>();
        foreach (var chunk in facts.Chunk(WmsSerialSupport.ChunkSize))
        {
            var ids = chunk.Select(item => item.ItemId).ToList();
            var balances = await Balances(context, ids).ToListAsync(cancellationToken).ConfigureAwait(false);
            var counts = await SerialCounts(context, ids).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(SerialStockDeviationRules.Compute(
                chunk,
                balances.Select(balance => new StockFact(balance.ItemId, balance.LocationId.Value, balance.Quantity)),
                counts.Select(count => new SerialCountFact(count.ItemId, count.LocationId!.Value.Value, count.Count))));
            if (result.Count > maxRows)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>Reihenfolge des Durchlaufs: Artikelnummer ohne Gross/Klein, dann Id (wie <c>SerialDeviationSupport</c>).</summary>
    internal static IReadOnlyList<WmsSerialItemRow> ScanOrder(IEnumerable<WmsSerialItemRow> items) =>
        items.OrderBy(item => item.Number, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id.Value).ToList();

    /// <summary>Kundenartikel mit Seriennummern (des Lagerkunden bzw. aller); Index <c>wms_items (tenant_id, client_id)</c>.</summary>
    internal static IQueryable<WmsSerialItemRow> SerialItems(WarehouseDbContext context, Guid? clientId)
    {
        var query = context.Set<WmsItem>().AsNoTracking().Where(item => item.HasSerialNumbers);
        if (clientId is { } id && id != Guid.Empty)
        {
            var client = WmsClientId.From(id);
            query = query.Where(item => item.ClientId == client);
        }

        return query
            .OrderBy(item => item.Id)
            .Take(MaxItems + 1)
            .Select(item => new WmsSerialItemRow(item.Id, item.ClientId, item.Number, item.Name));
    }

    /// <summary>Bestände der Artikel ungleich 0; Index <c>stock_balances (tenant_id, item_id)</c>.</summary>
    internal static IQueryable<StockBalance> Balances(WarehouseDbContext context, IReadOnlyCollection<Guid> itemIds) =>
        context.Set<StockBalance>().AsNoTracking().Where(balance => itemIds.Contains(balance.ItemId) && balance.Quantity != 0m);

    /// <summary>Zahl der Seriennummern an Lager (Zustand 1, 2) je Artikel und Fach; Index <c>serial_numbers (tenant_id, item_id)</c>.</summary>
    internal static IQueryable<WmsSerialCountRow> SerialCounts(WarehouseDbContext context, IReadOnlyCollection<Guid> itemIds) =>
        context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => itemIds.Contains(serial.ItemId)
                && serial.Origin == DataOrigin.Wms
                && serial.Kind == SerialKind.Serial
                && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned)
                && serial.LocationId != null)
            .GroupBy(serial => new { serial.ItemId, serial.LocationId })
            .Select(group => new WmsSerialCountRow(group.Key.ItemId, group.Key.LocationId, group.Count()));
}

/// <summary>Ein Kundenartikel mit Seriennummern.</summary>
internal sealed record WmsSerialItemRow(WmsItemId Id, WmsClientId ClientId, string Number, string Name);

/// <summary>Zahl der Seriennummern je Artikel und Fach.</summary>
internal sealed record WmsSerialCountRow(Guid ItemId, StorageLocationId? LocationId, int Count);
