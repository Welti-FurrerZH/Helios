using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Structure;

/// <summary>Gemeinsames der Lagerstruktur (Paket LS): begrenzte Lesezugriffe, Meldungen.</summary>
internal static class StructureSupport
{
    /// <summary>Sprache der Artikelbezeichnungen (wie das Mietkonto).</summary>
    public const string Language = "de";

    /// <summary>Höchstens so viele Orte bzw. Artikel je Aufruf eines Repositorys (Entwurf «Lager» 8.3).</summary>
    public const int ChunkSize = 500;

    /// <summary>Höchste Seitengrösse der Listen.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seitennummer (schützt die Rechnung des Versatzes).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchste Länge eines Suchtexts.</summary>
    public const int SearchMaxLength = 200;

    /// <summary>Gleichzeitige Änderung (Versionsmarke).</summary>
    public static ConflictError Changed() =>
        new("Der Lagerort wurde inzwischen von jemand anderem geändert. Bitte neu laden.");

    /// <summary>Bereich des Benutzers über den Port; leer ohne Port, ohne Benutzer oder ohne Bereich.</summary>
    public static async Task<Guid?> UserDepartmentAsync(ICurrentUser user, IWarehouseNames names, CancellationToken ct)
    {
        if (!names.IsAvailable || user.Id is not { } userId || userId.Value == Guid.Empty)
        {
            return null;
        }

        var department = await names.GetUserDepartmentIdAsync(userId.Value, ct).ConfigureAwait(false);
        return department is { } id && id != Guid.Empty ? id : null;
    }

    /// <summary>Bestände an den Orten, in Teilen zu <see cref="ChunkSize"/>.</summary>
    public static async Task<IReadOnlyList<StockBalance>> StockAtAsync(
        IStockRepository stock,
        IReadOnlyCollection<StorageLocationId> ids,
        CancellationToken ct)
    {
        var result = new List<StockBalance>();
        foreach (var chunk in ids.Distinct().Chunk(ChunkSize))
        {
            result.AddRange(await stock.ListAtAsync(chunk, ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>Belegungen an den Orten, in Teilen zu <see cref="ChunkSize"/>.</summary>
    public static async Task<IReadOnlyList<LocationOccupancy>> OccupanciesAtAsync(
        ILocationOccupancyRepository occupancies,
        IReadOnlyCollection<StorageLocationId> ids,
        CancellationToken ct)
    {
        var result = new List<LocationOccupancy>();
        foreach (var chunk in ids.Distinct().Chunk(ChunkSize))
        {
            result.AddRange(await occupancies.ListAtAsync(chunk, ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>Welche der Orte belegt sind, in Teilen zu <see cref="ChunkSize"/>.</summary>
    public static async Task<IReadOnlySet<StorageLocationId>> OccupiedAsync(
        ILocationOccupancyRepository occupancies,
        IReadOnlyCollection<StorageLocationId> ids,
        CancellationToken ct)
    {
        var result = new HashSet<StorageLocationId>();
        foreach (var chunk in ids.Distinct().Chunk(ChunkSize))
        {
            result.UnionWith(await occupancies.OccupiedAsync(chunk, ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>
    /// Was einem Löschen (R-L04) und dem Ändern von OZL/ZFL durch einen Nicht-Administrator (R-L05)
    /// entgegensteht: untergeordnete Orte, Bestand, Belegung; <c>null</c> = nichts.
    /// </summary>
    public static async Task<string?> BlockingRuleAsync(
        StorageLocationId id,
        LocationTree tree,
        IStockRepository stock,
        ILocationOccupancyRepository occupancies,
        CancellationToken ct)
    {
        var hasChildren = tree.ChildrenOf(id).Count > 0;
        var hasStock = !hasChildren
            && (await stock.ListAtAsync([id], ct).ConfigureAwait(false)).Any(balance => balance.Quantity != 0m);
        var hasOccupancy = !hasChildren && !hasStock
            && (await occupancies.OccupiedAsync([id], ct).ConfigureAwait(false)).Contains(id);
        return LocationRules.CannotDeleteRule(hasChildren, hasStock, hasOccupancy);
    }

    /// <summary>Meldung zu einem Regelnamen aus <see cref="LocationRules.CannotDeleteRule"/> beim Löschen.</summary>
    public static string DeleteMessage(string rule) => rule switch
    {
        WarehouseRuleNames.LocationHasChildren => "Der Ort hat untergeordnete Orte und lässt sich nicht löschen.",
        WarehouseRuleNames.LocationHasStock => "Am Ort liegt Bestand; er lässt sich nicht löschen.",
        WarehouseRuleNames.LocationHasOccupancy => "Der Ort ist mit Kundengütern belegt und lässt sich nicht löschen.",
        _ => "Der Ort lässt sich nicht löschen.",
    };

    /// <summary>R-L05: OZL/ZFL ändert ein Nicht-Administrator nur an einem leeren Fach.</summary>
    public const string FlagsBlockedMessage =
        "OZL und ZFL lassen sich nur an einem Fach ohne untergeordnete Orte, Bestand und Belegung ändern; sonst nur durch den Administrator.";

    /// <summary>Leere Guid gilt als «ohne».</summary>
    public static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}

/// <summary>Reihenfolge des Baums (rein, getestet).</summary>
internal static class StructureTree
{
    /// <summary>
    /// Alle Orte in der Reihenfolge des Baums: Lagerhäuser nach Bezeichnung, je darunter die Kinder nach
    /// Bezeichnung (R-L09), danach Container und Liftvans «nicht im Lager»; zuletzt Orte aus fehlerhaften
    /// Daten (unter einem unbekannten Ort, im Kreis) in der Reihenfolge der Eingabe.
    /// </summary>
    public static IReadOnlyList<LocationNode> Ordered(LocationTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var result = new List<LocationNode>(tree.Nodes.Count);
        var seen = new HashSet<StorageLocationId>();
        foreach (var root in tree.ChildrenOf(null).Concat(tree.Unplaced))
        {
            Visit(tree, root, result, seen);
        }

        foreach (var node in tree.Nodes)
        {
            if (seen.Add(node.Id))
            {
                result.Add(node);
            }
        }

        return result;
    }

    private static void Visit(LocationTree tree, LocationNode root, List<LocationNode> result, HashSet<StorageLocationId> seen)
    {
        var pending = new Stack<LocationNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!seen.Add(node.Id))
            {
                continue;
            }

            result.Add(node);
            var children = tree.ChildrenOf(node.Id);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                pending.Push(children[index]);
            }
        }
    }
}

/// <summary>Inhaltsliste eines Orts (R-L11; rein, getestet).</summary>
internal static class LocationContentBuilder
{
    /// <summary>Name eines Artikels, den der Artikelstamm nicht liefert.</summary>
    public const string UnknownItemName = "(Artikel unbekannt)";

    /// <summary>Name einer Belegung ohne bekannten Kunden.</summary>
    public const string UnknownCustomerName = "(ohne Kunde)";

    /// <summary>
    /// Zuerst die untergeordneten Orte (Reihenfolge des Baums; ein belegter Ort zeigt Aufträge und Kunden
    /// seiner Güter ohne Doppel), dann die Bestände nach Bezeichnung, dann die Belegungen nach Kunde und Auftrag.
    /// </summary>
    /// <param name="locationId">Der gewählte Ort.</param>
    /// <param name="children">Seine direkten Kinder (<see cref="LocationTree.ChildrenOf"/>).</param>
    /// <param name="stock">Bestände am Ort.</param>
    /// <param name="occupancies">Belegungen am Ort und an seinen Kindern.</param>
    /// <param name="items">Artikel nach Id.</param>
    /// <param name="customerNames">Kundennamen nach Id.</param>
    public static IReadOnlyList<ContentRowDto> Build(
        StorageLocationId locationId,
        IReadOnlyList<LocationNode> children,
        IReadOnlyList<StockBalance> stock,
        IReadOnlyList<LocationOccupancy> occupancies,
        IReadOnlyDictionary<Guid, WarehouseItem> items,
        IReadOnlyDictionary<Guid, string> customerNames)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(occupancies);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(customerNames);

        var rows = new List<ContentRowDto>(children.Count + stock.Count + occupancies.Count);
        var byLocation = occupancies.ToLookup(occupancy => occupancy.LocationId);

        foreach (var child in children)
        {
            var goods = byLocation[child.Id].ToList();
            var orders = goods.Where(occupancy => occupancy.OrderNumber is not null)
                .Select(occupancy => occupancy.OrderNumber!.Value)
                .Distinct()
                .ToList();
            var customers = goods.Select(occupancy => CustomerName(occupancy, customerNames))
                .Where(name => name != UnknownCustomerName)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            rows.Add(new ContentRowDto(
                ContentRowKinds.Location,
                child.Id.Value,
                child.Id.Value,
                null,
                child.Label,
                null,
                orders,
                string.Join(", ", customers),
                null));
        }

        rows.AddRange(stock
            .Where(balance => balance.LocationId == locationId && balance.Quantity != 0m)
            .Select(balance => new ContentRowDto(
                ContentRowKinds.Stock,
                balance.Id.Value,
                balance.LocationId.Value,
                balance.ItemId,
                items.TryGetValue(balance.ItemId, out var item)
                    ? LocationRules.StockLabel(item.Name, item.GroupTypeNumber)
                    : UnknownItemName,
                balance.Quantity,
                [],
                string.Empty,
                balance.StoredSince))
            .OrderBy(row => row.Name, LocationRules.LabelOrder)
            .ThenBy(row => row.Id));

        rows.AddRange(byLocation[locationId]
            .Select(occupancy =>
            {
                var customer = CustomerName(occupancy, customerNames);
                return new ContentRowDto(
                    ContentRowKinds.Occupancy,
                    occupancy.Id,
                    occupancy.LocationId.Value,
                    occupancy.ItemId,
                    customer,
                    occupancy.Quantity,
                    occupancy.OrderNumber is { } number ? new[] { number } : Array.Empty<int>(),
                    customer == UnknownCustomerName ? string.Empty : customer,
                    null);
            })
            .OrderBy(row => row.Name, LocationRules.LabelOrder)
            .ThenBy(row => row.OrderNumbers.Count == 0 ? int.MaxValue : row.OrderNumbers[0])
            .ThenBy(row => row.Id));

        return rows;
    }

    private static string CustomerName(LocationOccupancy occupancy, IReadOnlyDictionary<Guid, string> customerNames) =>
        occupancy.CustomerId is { } id && customerNames.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name)
            ? name.Trim()
            : UnknownCustomerName;
}

/// <summary>Bestand je Artikel (R-L51; rein, getestet).</summary>
internal static class ItemStockCalculator
{
    /// <summary>
    /// Je verlangtem Artikel (Reihenfolge der Anfrage, ohne Doppel): Bestand an allen Orten des Baums und
    /// Bestand an Orten mit Freigabe für den Bereich (R-L51). Ohne Bereich ist «verfügbar» 0.
    /// </summary>
    public static IReadOnlyList<ItemStockDto> Compute(
        IReadOnlyList<Guid> itemIds,
        IReadOnlyList<StockBalance> balances,
        LocationTree tree,
        Guid? departmentId)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        ArgumentNullException.ThrowIfNull(balances);
        ArgumentNullException.ThrowIfNull(tree);

        var byItem = balances.ToLookup(balance => balance.ItemId);
        return itemIds.Distinct()
            .Select(itemId =>
            {
                var total = 0m;
                var available = 0m;
                foreach (var balance in byItem[itemId])
                {
                    var node = tree.Find(balance.LocationId);
                    if (node is null)
                    {
                        // Bestand an einem gelöschten oder unbekannten Ort zählt nicht.
                        continue;
                    }

                    total += balance.Quantity;
                    if (departmentId is { } department && node.ShareDepartmentIds.Contains(department))
                    {
                        available += balance.Quantity;
                    }
                }

                return new ItemStockDto(itemId, total, available);
            })
            .ToList();
    }
}

/// <summary>Ortsauswahl (R-L10, R-L05; rein, getestet).</summary>
internal static class LocationOptionBuilder
{
    /// <summary>Die Arten ohne Angabe: Fach, Container, Liftvan (Quelle und Ziel).</summary>
    public static readonly IReadOnlyList<StorageLocationKind> DefaultKinds =
        [StorageLocationKind.Bin, StorageLocationKind.Container, StorageLocationKind.Liftvan];

    /// <summary>
    /// Orte der Arten im Sichtbereich, eingelagert (in einem Lagerhaus; ausgecheckte sind weder Quelle noch
    /// Ziel, R-L07), nach Pfad. <paramref name="quantities"/> ist der Bestand je Ort (des verlangten Artikels
    /// bzw. aller Artikel); <paramref name="stockOnly"/> lässt nur Orte mit Bestand über 0.
    /// <paramref name="showQuantity"/> hängt die Menge an den Pfad (Quellen).
    /// </summary>
    public static IReadOnlyList<LocationOptionDto> Build(
        LocationTree tree,
        WarehouseScope scope,
        IReadOnlyCollection<StorageLocationKind> kinds,
        IReadOnlyDictionary<StorageLocationId, decimal> quantities,
        bool stockOnly,
        bool showQuantity,
        string? search)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(quantities);

        var wanted = kinds.Count == 0 ? DefaultKinds.ToHashSet() : kinds.ToHashSet();
        var text = (search ?? string.Empty).Trim();
        return tree.Nodes
            .Where(node => wanted.Contains(node.Kind) && tree.IsInWarehouse(node.Id) && scope.CanSee(tree, node.Id))
            .Select(node =>
            {
                decimal? quantity = quantities.TryGetValue(node.Id, out var value) && value != 0m ? value : null;
                return (Node: node, Quantity: quantity, Path: tree.PathOf(node.Id));
            })
            .Where(entry => !stockOnly || entry.Quantity > 0m)
            .Select(entry => new LocationOptionDto(
                entry.Node.Id.Value,
                entry.Node.Kind,
                LocationRules.SelectionPath(entry.Path, entry.Node.IsBonded, entry.Node.IsFreeZone, showQuantity ? entry.Quantity : null),
                entry.Node.IsBonded,
                entry.Node.IsFreeZone,
                showQuantity ? entry.Quantity : null))
            .Where(option => text.Length == 0 || option.Path.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(option => option.Path, LocationRules.LabelOrder)
            .ThenBy(option => option.Id)
            .ToList();
    }
}
