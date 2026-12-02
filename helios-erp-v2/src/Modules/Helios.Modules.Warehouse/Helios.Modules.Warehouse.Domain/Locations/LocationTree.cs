using Helios.Modules.Warehouse.Domain.Rules;

namespace Helios.Modules.Warehouse.Domain.Locations;

/// <summary>
/// Ein Ort im Baum (Entwurf «Lager» 8.3): die Angaben, die Baum, Pfad und Sichtbereich brauchen.
/// </summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ParentId">Übergeordneter Ort; leer beim Lagerhaus und bei Container/Liftvan «nicht im Lager».</param>
/// <param name="Kind">Art.</param>
/// <param name="Name">Name (bei Container/Liftvan der Text).</param>
/// <param name="Number">Nummer (nur Container/Liftvan).</param>
/// <param name="IsBonded">«OZL» (nur Fach).</param>
/// <param name="IsFreeZone">«ZFL» (nur Fach).</param>
/// <param name="IsCheckedIn">«im Lager».</param>
/// <param name="DepartmentId">Bereich (nur Lagerhaus).</param>
/// <param name="ShareDepartmentIds">Freigaben (nur Fach, Container, Liftvan).</param>
/// <param name="Version">Versionsmarke des Orts.</param>
public sealed record LocationNode(
    StorageLocationId Id,
    StorageLocationId? ParentId,
    StorageLocationKind Kind,
    string Name,
    string Number,
    bool IsBonded,
    bool IsFreeZone,
    bool IsCheckedIn,
    Guid? DepartmentId,
    IReadOnlyList<Guid> ShareDepartmentIds,
    uint Version)
{
    /// <summary>Bezeichnung im Baum (R-L09).</summary>
    public string Label => LocationRules.Label(Kind, Name, Number, IsBonded, IsFreeZone);

    /// <summary>Fach, Container oder Liftvan.</summary>
    public bool IsStockLocation => LocationRules.IsStockLocation(Kind);
}

/// <summary>
/// Der Baum der Lagerorte als Wert (rein, ohne Datenzugriff; Entwurf «Lager» 8.3): Kinder je Ebene
/// nach Bezeichnung (R-L09), Nachkommen (R-L03), Lagerhaus eines Orts (R-L05) und Pfad (R-L10).
/// </summary>
/// <remarks>
/// Fehlerhafte Daten (ein Ort unter einem unbekannten Ort, ein Kreis) brechen nichts: Ein solcher Ort
/// hat kein Lagerhaus, und sein Pfad endet dort, wo die Kette abbricht.
/// </remarks>
public sealed class LocationTree
{
    private readonly Dictionary<StorageLocationId, LocationNode> _byId;
    private readonly Dictionary<StorageLocationId, List<LocationNode>> _children = [];
    private readonly List<LocationNode> _roots = [];
    private readonly List<LocationNode> _unplaced = [];

    /// <summary>Baut den Baum aus den Orten (Doppel derselben Id: der erste gilt).</summary>
    public LocationTree(IReadOnlyList<LocationNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        _byId = new Dictionary<StorageLocationId, LocationNode>(nodes.Count);
        var unique = new List<LocationNode>(nodes.Count);
        foreach (var node in nodes)
        {
            if (_byId.TryAdd(node.Id, node))
            {
                unique.Add(node);
            }
        }

        Nodes = unique;
        foreach (var node in unique)
        {
            if (node.ParentId is { } parent)
            {
                if (!_children.TryGetValue(parent, out var list))
                {
                    list = [];
                    _children[parent] = list;
                }

                list.Add(node);
            }
            else if (node.Kind == StorageLocationKind.Warehouse)
            {
                _roots.Add(node);
            }
            else
            {
                _unplaced.Add(node);
            }
        }

        Sort(_roots);
        Sort(_unplaced);
        foreach (var list in _children.Values)
        {
            Sort(list);
        }
    }

    /// <summary>Alle Orte in der Reihenfolge der Eingabe.</summary>
    public IReadOnlyList<LocationNode> Nodes { get; }

    /// <summary>Container und Liftvans «nicht im Lager» (ohne übergeordneten Ort), nach Bezeichnung.</summary>
    public IReadOnlyList<LocationNode> Unplaced => _unplaced;

    /// <summary>Der Ort; <c>null</c>, wenn er im Baum fehlt.</summary>
    public LocationNode? Find(StorageLocationId id) => _byId.GetValueOrDefault(id);

    /// <summary>Die direkten Kinder nach Bezeichnung (R-L09); <c>null</c> = die Wurzeln (Lagerhäuser).</summary>
    public IReadOnlyList<LocationNode> ChildrenOf(StorageLocationId? parentId) =>
        parentId is { } parent
            ? _children.TryGetValue(parent, out var list) ? list : []
            : _roots;

    /// <summary>Alle Orte unter <paramref name="id"/> (ohne ihn selbst; R-L03).</summary>
    public IReadOnlyCollection<StorageLocationId> DescendantsOf(StorageLocationId id)
    {
        var result = new HashSet<StorageLocationId>();
        var pending = new Stack<StorageLocationId>();
        pending.Push(id);
        while (pending.Count > 0)
        {
            foreach (var child in ChildrenOf(pending.Pop()))
            {
                if (child.Id != id && result.Add(child.Id))
                {
                    pending.Push(child.Id);
                }
            }
        }

        return result;
    }

    /// <summary>Das Lagerhaus über dem Ort (bei einem Lagerhaus es selbst); <c>null</c> bei Container/Liftvan «nicht im Lager».</summary>
    public LocationNode? WarehouseOf(StorageLocationId id)
    {
        foreach (var node in Chain(id))
        {
            if (node.Kind == StorageLocationKind.Warehouse)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Der Ort liegt in einem Lagerhaus (eingelagert, auch in einem eingelagerten Container).</summary>
    public bool IsInWarehouse(StorageLocationId id) => WarehouseOf(id) is not null;

    /// <summary>Pfad ohne Zusätze, Bezeichnungen mit «/» verbunden (R-L10), vom Lagerhaus bis zum Ort; leer, wenn der Ort fehlt.</summary>
    public string PathOf(StorageLocationId id)
    {
        var elements = Chain(id).Select(node => LocationRules.PathElement(node.Kind, node.Name, node.Number)).ToList();
        elements.Reverse();
        return LocationRules.Path(elements);
    }

    // Der Ort und seine Vorfahren, vom Ort nach oben; bricht bei einem unbekannten Ort oder einem Kreis ab.
    private IEnumerable<LocationNode> Chain(StorageLocationId id)
    {
        var seen = new HashSet<StorageLocationId>();
        var current = Find(id);
        while (current is not null && seen.Add(current.Id))
        {
            yield return current;
            current = current.ParentId is { } parent ? Find(parent) : null;
        }
    }

    private static void Sort(List<LocationNode> nodes) =>
        nodes.Sort((left, right) =>
        {
            var byLabel = LocationRules.LabelOrder.Compare(left.Label, right.Label);
            return byLabel != 0 ? byLabel : left.Id.Value.CompareTo(right.Id.Value);
        });
}
