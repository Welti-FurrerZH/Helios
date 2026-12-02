using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common;

/// <summary>
/// Lagerorte für das Kundenlager (R-KL-01 bis R-KL-03): einmal je Anfrage der Baum über
/// <see cref="IWarehouseTreeReader"/>, daraus Pfad, Wählbarkeit und Bereich.
/// </summary>
public interface IStorageLocations
{
    /// <summary>Die Sicht auf den Baum (je Anfrage einmal geladen).</summary>
    Task<StorageLocationView> GetAsync(CancellationToken ct = default);
}

/// <summary>Sicht auf den Baum der Lagerorte (rein, ohne Datenzugriff).</summary>
public sealed class StorageLocationView
{
    /// <summary>Anzeige eines Orts, der im Baum fehlt (gelöscht oder unbekannt).</summary>
    public const string DeletedPath = "(gelöscht)";

    /// <summary>Erzeugt die Sicht.</summary>
    public StorageLocationView(LocationTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        Tree = tree;
    }

    /// <summary>Der Baum.</summary>
    public LocationTree Tree { get; }

    /// <summary>
    /// Pfad in Auswahllisten (R-KL-02, <c>LE</c> R-L10): Namen von der Wurzel her mit «/», bei Fächern «; (OZL)»
    /// bzw. «; (ZFL)»; leer ohne Ort, <see cref="DeletedPath"/> für einen Ort, der im Baum fehlt.
    /// </summary>
    public string PathOf(StorageLocationId? id)
    {
        if (id is not { } locationId || locationId.IsEmpty)
        {
            return string.Empty;
        }

        var node = Tree.Find(locationId);
        return node is null
            ? DeletedPath
            : LocationRules.SelectionPath(Tree.PathOf(locationId), node.IsBonded, node.IsFreeZone, null);
    }

    /// <summary>
    /// R-KL-01, R-KL-03: Fach, Container oder Liftvan (Arten 4 bis 6), in einem Lagerhaus (eingelagert), nicht
    /// gelöscht und im Sichtbereich.
    /// </summary>
    public bool IsSelectable(StorageLocationId id, WarehouseScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var node = Tree.Find(id);
        return node is not null
            && LocationRules.IsStockLocation(node.Kind)
            && Tree.IsInWarehouse(id)
            && scope.CanSee(Tree, id);
    }

    /// <summary>Bereich des Lagerhauses über dem Ort; <c>null</c> ohne Lagerhaus oder ohne Bereich.</summary>
    public Guid? WarehouseDepartmentOf(StorageLocationId id) => Tree.WarehouseOf(id)?.DepartmentId;
}

/// <summary>
/// Umsetzung von <see cref="IStorageLocations"/>: lädt den Baum beim ersten Aufruf und hält ihn für die Anfrage
/// (registriert je Anfrage).
/// </summary>
public sealed class StorageLocations(IWarehouseTreeReader treeReader) : IStorageLocations
{
    private StorageLocationView? _view;

    /// <inheritdoc />
    public async Task<StorageLocationView> GetAsync(CancellationToken ct = default)
    {
        if (_view is not null)
        {
            return _view;
        }

        var tree = await treeReader.LoadAsync(ct).ConfigureAwait(false);
        _view = new StorageLocationView(tree);
        return _view;
    }
}
