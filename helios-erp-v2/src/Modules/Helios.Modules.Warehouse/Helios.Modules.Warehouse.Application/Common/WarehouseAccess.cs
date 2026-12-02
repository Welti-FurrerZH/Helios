using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Common;

/// <summary>
/// Sichtbereich des Benutzers (R-L05): Nicht-Administratoren sehen und bebuchen nur Lagerhäuser ihres
/// Bereichs; Administratoren und Benutzer ohne (bekannten) Bereich sehen alles.
/// </summary>
/// <param name="IsAdministrator">Der Benutzer ist Administrator.</param>
/// <param name="DepartmentId">Bereich des Benutzers; leer = alle.</param>
public sealed record WarehouseScope(bool IsAdministrator, Guid? DepartmentId)
{
    /// <summary>Der Benutzer sieht alle Lagerhäuser.</summary>
    public bool SeesAll => IsAdministrator || DepartmentId is null;

    /// <summary>
    /// Der Ort liegt im Sichtbereich: unter einem Lagerhaus des Bereichs; Container und Liftvans
    /// «nicht im Lager» sind für alle sichtbar. Ein Ort, der im Baum fehlt (gelöscht, unbekannt), nie.
    /// </summary>
    public bool CanSee(LocationTree tree, StorageLocationId locationId)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var node = tree.Find(locationId);
        if (node is null)
        {
            return false;
        }

        if (SeesAll)
        {
            return true;
        }

        var warehouse = tree.WarehouseOf(locationId);
        if (warehouse is not null)
        {
            return warehouse.DepartmentId == DepartmentId;
        }

        // Container oder Liftvan «nicht im Lager» (auch ein Liftvan in einem solchen Container) ist
        // sichtbar (R-L05). Ein Ort ohne Lagerhaus aus fehlerhaften Daten bleibt verborgen.
        var root = RootOf(tree, node);
        return root.ParentId is null && LocationRules.IsMovable(root.Kind);
    }

    private static LocationNode RootOf(LocationTree tree, LocationNode node)
    {
        var seen = new HashSet<StorageLocationId> { node.Id };
        var current = node;
        while (current.ParentId is { } parentId && tree.Find(parentId) is { } parent && seen.Add(parent.Id))
        {
            current = parent;
        }

        return current;
    }
}

/// <summary>Ermittelt den Sichtbereich (Entwurf «Lager» 8.3).</summary>
public static class WarehouseAccess
{
    /// <summary>
    /// Administrator: alles. Sonst der Bereich des Benutzers über <see cref="IWarehouseNames"/>;
    /// unbekannt (Port nicht angeschlossen, Benutzer ohne Bereich) = alles, nur das Recht entscheidet
    /// (wie Disposition).
    /// </summary>
    public static async Task<WarehouseScope> GetScopeAsync(ICurrentUser user, IWarehouseNames names, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(names);

        if (WarehousePermissions.IsAdministrator(user))
        {
            return new WarehouseScope(true, null);
        }

        if (!names.IsAvailable || user.Id is not { } userId || userId.Value == Guid.Empty)
        {
            return new WarehouseScope(false, null);
        }

        var departmentId = await names.GetUserDepartmentIdAsync(userId.Value, ct).ConfigureAwait(false);
        return new WarehouseScope(false, departmentId is { } id && id != Guid.Empty ? id : null);
    }
}
