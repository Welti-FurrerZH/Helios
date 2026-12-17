using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

/// <summary>
/// Nachschlagen für Gerät, Handbuchung und Masken (Entwurf «WMS-Kern» 6.6; Paket WL): Codes, Platzcodes, Prüfung je
/// Zweck, Inhalt eines Fachs, Orte eines Kundenartikels. Liest ohne Verfolgung.
/// </summary>
internal sealed class WmsScanLookup(
    WarehouseDbContext context,
    IWmsLocationCodes codes,
    IWmsLocationReader locationReader,
    IWmsOrderRepository orders,
    IStockRepository stock)
    : IWmsScanLookup
{
    /// <summary>Höchstens so viele Seriennummern zeigt der Inhalt eines Fachs.</summary>
    public const int MaxSerialsPerBin = 5_000;

    /// <summary>Höchstens so viele Orte liefern die Fachhinweise eines Kundenartikels.</summary>
    public const int MaxItemLocations = 200;

    /// <inheritdoc />
    public async Task<WmsCodeInfo?> FindCodeAsync(string code, CancellationToken cancellationToken)
    {
        var number = WmsValues.Clean(code);
        if (number.Length == 0 || number.Length > WmsValues.SerialNumberMaxLength)
        {
            return null;
        }

        // Seriennummer vor Artikelcode (WR-24); Index (tenant_id, origin, number).
        var found = await WmsSerialSupport.Project(ByNumber(context, number))
            .OrderBy(serial => serial.Kind)
            .Take(2)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return found.Count == 0 ? null : (await ToInfosAsync(found, cancellationToken).ConfigureAwait(false))[0];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsCodeInfo>> FindManyAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialIds);
        var found = new List<WmsSerialProjection>();
        foreach (var chunk in serialIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsSerialSupport.ChunkSize))
        {
            // Nur Herkunft WMS wie FindCodeAsync: Seriennummern des ERP fehlen (auch für Etiketten und «gedruckt»).
            found.AddRange(await WmsSerialSupport.Project(WmsSerialReader.ByIds(context, chunk))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return await ToInfosAsync(found, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<WmsBinRefDto> ResolveLocationCodeAsync(string code, CancellationToken cancellationToken)
    {
        var text = WmsValues.Clean(code);
        if (!WmsLocationCode.TryParse(text, out _))
        {
            return new WmsBinRefDto(text, null, string.Empty, WmsRuleNames.LocationCodeInvalid, $"«{text}» ist kein Platzcode «Lager-Geschoss-Regal-Fach».");
        }

        var resolved = (await locationReader.ResolveCodesAsync([text], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (resolved?.LocationId is not { } locationId)
        {
            var rule = resolved?.Rule ?? WmsRuleNames.LocationUnknown;
            var message = rule == WmsRuleNames.LocationAmbiguous
                ? $"Der Platzcode «{text}» passt auf mehrere Fächer."
                : rule == WmsRuleNames.LocationCodeInvalid
                    ? $"«{text}» ist kein Platzcode «Lager-Geschoss-Regal-Fach»."
                    : $"Den Platzcode «{text}» gibt es nicht.";
            return new WmsBinRefDto(text, null, string.Empty, rule, message);
        }

        var info = (await codes.GetAsync([locationId.Value], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(locationId.Value);
        return new WmsBinRefDto(info?.Code is { Length: > 0 } formatted ? formatted : text, locationId.Value, info?.Path ?? string.Empty, null, string.Empty);
    }

    /// <inheritdoc />
    public async Task<WmsCodeCheck> CheckForPurposeAsync(WmsBookingKind kind, WmsCodeInfo code, Guid? taskId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (taskId is { } task && task != Guid.Empty)
        {
            var order = await orders.GetByTaskAsync(task, cancellationToken).ConfigureAwait(false);
            if (order is not null && order.ClientId.Value != code.ClientId)
            {
                return new WmsCodeCheck(false, WmsRuleNames.SerialWrongClient, $"«{code.Code}» gehört zu einem anderen Lagerkunden als der Auftrag.", false);
            }
        }

        return WmsScanRules.Check(kind, code);
    }

    /// <inheritdoc />
    public async Task<WmsBinContentDto?> GetBinContentAsync(Guid locationId, string language, CancellationToken cancellationToken)
    {
        var info = (await codes.GetAsync([locationId], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(locationId);
        if (info is null || info.IsDeleted)
        {
            return null;
        }

        var binId = StorageLocationId.From(locationId);
        var balances = (await stock.ListAtAsync([binId], cancellationToken).ConfigureAwait(false))
            .Where(balance => balance.Quantity != 0m)
            .ToList();
        var bin = (StorageLocationId?)binId;
        var serials = await context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.LocationId == bin
                && serial.Origin == DataOrigin.Wms
                && serial.Kind == SerialKind.Serial
                && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned))
            .OrderBy(serial => serial.Number)
            .Take(MaxSerialsPerBin)
            .Select(serial => new { serial.ItemId, serial.Number })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Nur Kundenartikel (Artikel des Moduls Artikel zeigt die Maske «Lager»), mit der Karte für das Gerät (Teil 3 6.1).
        var items = await WmsSerialSupport.ItemsAsync(
                context,
                balances.Select(balance => balance.ItemId).Concat(serials.Select(serial => serial.ItemId)),
                cancellationToken)
            .ConfigureAwait(false);
        var clientNames = await WmsSerialSupport.ClientNamesAsync(context, items.Values.Select(item => item.ClientId), cancellationToken).ConfigureAwait(false);
        var withPicture = await WmsSerialSupport.ItemsWithPictureAsync(context, items.Keys, cancellationToken).ConfigureAwait(false);
        var lines = BinItems(
            balances.Select(balance => (balance.ItemId, balance.Quantity)).ToList(),
            serials.Select(serial => (serial.ItemId, serial.Number)).ToList(),
            items,
            clientNames,
            withPicture,
            language);
        return new WmsBinContentDto(locationId, info.Code, info.Path, lines);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Nur Fächer eines Lagerhauses (nicht gelöscht), wie der Buchungsweg sie als Quelle annimmt
    /// (<c>WmsBookingPlanner.IsBin</c>); Bestand an anderen Orten (Lagerhaus, Geschoss, Regal, Container ausserhalb) kann
    /// das Gerät nicht buchen. Vorher zählte jeder Ort, und «Auftrag Auslagern», «Entsorgen» und «Umlagern Ausgang» wiesen
    /// einen Mengenartikel mit einem Fach und Bestand an einem weiteren Ort ab (Abgleich T3, W6b).
    /// </remarks>
    public async Task<IReadOnlyList<WmsItemLocationDto>> GetItemLocationsAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var balances = (await stock.ListOfItemAsync(itemId, cancellationToken).ConfigureAwait(false))
            .Where(balance => balance.Quantity != 0m)
            .ToList();
        var locations = await WmsSerialSupport.CodesAsync(codes, balances.Select(balance => balance.LocationId.Value), cancellationToken).ConfigureAwait(false);

        // Jüngster Bestand zuerst, höchstens 200 Fächer (Vertrag; Fachhinweise und Fachwahl am Gerät, Teil 3).
        return balances
            .Where(balance => locations.TryGetValue(balance.LocationId.Value, out var info) && IsBin(info))
            .OrderByDescending(balance => balance.StoredSince)
            .ThenBy(balance => balance.LocationId.Value)
            .Take(MaxItemLocations)
            .Select(balance => new WmsItemLocationDto(
                balance.LocationId.Value,
                locations[balance.LocationId.Value].Display,
                balance.Quantity,
                balance.StoredSince))
            .ToList();
    }

    /// <summary>Ein Fach in einem Lagerhaus, nicht gelöscht (Quelle einer Buchung, Kern WR-43).</summary>
    internal static bool IsBin(WmsLocationCodeInfo info) =>
        info.Kind == StorageLocationKind.Bin && !info.IsDeleted && info.WarehouseId is not null;

    /// <summary>
    /// Die Zeilen des Inhalts eines Orts: je Kundenartikel Bestand (Summe), Seriennummern an Lager (nach Nummer) und
    /// Karte (Masse über 0, Farbe, Material, Lagerkunde, Bild), nach Artikelnummer. Artikel ohne Kundenartikel fehlen.
    /// </summary>
    internal static IReadOnlyList<WmsBinItemDto> BinItems(
        IReadOnlyList<(Guid ItemId, decimal Quantity)> balances,
        IReadOnlyList<(Guid ItemId, string Number)> serials,
        IReadOnlyDictionary<Guid, WmsItemFacts> items,
        IReadOnlyDictionary<Guid, string> clientNames,
        IReadOnlySet<Guid> withPicture,
        string language)
    {
        var serialsByItem = serials
            .GroupBy(serial => serial.ItemId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(serial => serial.Number).OrderBy(number => number, StringComparer.Ordinal).ToList());
        var quantities = balances.GroupBy(balance => balance.ItemId).ToDictionary(group => group.Key, group => group.Sum(balance => balance.Quantity));
        return items.Values
            .Where(item => quantities.ContainsKey(item.ItemId) || serialsByItem.ContainsKey(item.ItemId))
            .Select(item =>
            {
                var numbers = serialsByItem.GetValueOrDefault(item.ItemId) ?? [];
                var name = item.NameIn(language);
                return new WmsBinItemDto(
                    item.ItemId,
                    item.Number,
                    name,
                    item.ClientId,
                    item.HasSerialNumbers,
                    quantities.GetValueOrDefault(item.ItemId),
                    numbers.Count,
                    numbers,
                    new WmsItemCard(
                        item.ItemId,
                        item.Number,
                        name,
                        clientNames.GetValueOrDefault(item.ClientId) ?? string.Empty,
                        WmsSerialSupport.Positive(item.Width),
                        WmsSerialSupport.Positive(item.Length),
                        WmsSerialSupport.Positive(item.Height),
                        item.Color,
                        item.Material,
                        withPicture.Contains(item.ItemId)));
            })
            .OrderBy(line => line.ItemNumber, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.ItemId)
            .ToList();
    }

    /// <summary>Seriennummern und Artikelcodes der Herkunft WMS mit genau dieser Nummer.</summary>
    internal static IQueryable<SerialNumber> ByNumber(WarehouseDbContext context, string number) =>
        context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.Origin == DataOrigin.Wms && serial.Number == number);

    private async Task<IReadOnlyList<WmsCodeInfo>> ToInfosAsync(IReadOnlyList<WmsSerialProjection> found, CancellationToken cancellationToken)
    {
        if (found.Count == 0)
        {
            return [];
        }

        var items = await WmsSerialSupport.ItemsAsync(context, found.Select(serial => serial.ItemId), cancellationToken).ConfigureAwait(false);
        var locations = await WmsSerialSupport.CodesAsync(
                codes,
                found.Where(serial => serial.LocationId is not null).Select(serial => serial.LocationId!.Value.Value),
                cancellationToken)
            .ConfigureAwait(false);
        var lastIssues = await LastIssueTasksAsync(found.Where(serial => serial.Kind == SerialKind.Serial).Select(serial => serial.Id).ToList(), cancellationToken)
            .ConfigureAwait(false);
        return found
            .Select(serial =>
            {
                var item = items.GetValueOrDefault(serial.ItemId);
                var locationId = serial.LocationId?.Value;
                return new WmsCodeInfo(
                    serial.Id.Value,
                    serial.Number,
                    serial.ItemId,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    serial.ClientId?.Value ?? item?.ClientId ?? Guid.Empty,
                    serial.Kind == SerialKind.Serial,
                    serial.State,
                    locationId,
                    locationId is { } id && locations.TryGetValue(id, out var info) ? info.Display : string.Empty,
                    lastIssues.TryGetValue(serial.Id, out var task) ? task : null);
            })
            .ToList();
    }

    /// <summary>
    /// Etappe der letzten Auslagerung auf Auftrag je Seriennummer: jüngste Journalzeile «ausgelagert auf Auftrag»
    /// (Zustand 3) mit Kundenartikel-Zeile, deren Etappe.
    /// </summary>
    private async Task<IReadOnlyDictionary<SerialNumberId, Guid>> LastIssueTasksAsync(IReadOnlyList<SerialNumberId> serialIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<SerialNumberId, Guid>();
        var tenantId = context.CurrentTenantId;
        foreach (var chunk in serialIds.Distinct().Chunk(WmsSerialSupport.ChunkSize))
        {
            var ids = chunk.ToList();
            var latest = await context.Set<SerialJournalEntry>()
                .AsNoTracking()
                .Where(entry => ids.Contains(entry.SerialNumberId)
                    && entry.Move == SerialMove.Outbound
                    && entry.State == SerialState.Issued
                    && entry.OrderLineId != null)
                .GroupBy(entry => entry.SerialNumberId)
                .Select(group => group.OrderByDescending(entry => entry.CreatedAt).Select(entry => new { entry.SerialNumberId, entry.OrderLineId }).First())
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var lineIds = latest.Select(entry => WmsOrderLineId.From(entry.OrderLineId!.Value)).Distinct().ToList();
            var tasks = await context.Set<WmsOrderLine>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(line => line.TenantId == tenantId && lineIds.Contains(line.Id))
                .Select(line => new { line.Id, line.TaskId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var taskByLine = tasks.ToDictionary(line => line.Id.Value, line => line.TaskId);
            foreach (var entry in latest)
            {
                if (taskByLine.TryGetValue(entry.OrderLineId!.Value, out var task))
                {
                    result[entry.SerialNumberId] = task;
                }
            }
        }

        return result;
    }
}
