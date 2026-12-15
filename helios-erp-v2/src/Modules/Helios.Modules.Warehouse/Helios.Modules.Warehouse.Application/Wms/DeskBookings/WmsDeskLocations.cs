using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Orte der Handbuchung (WR-94): Angaben je Ort für die Regeln, die zulässigen Zielfächer und die Quellfächer. Liest den
/// Baum der Lagerorte und den Sichtbereich des Benutzers wie die Lagerbuchungen (<c>LE</c> R-L05, R-L21) und die
/// Platzcodes über <see cref="IWmsLocationCodes"/> (WL).
/// </summary>
public interface IWmsDeskLocations
{
    /// <summary>Der Baum und der Sichtbereich des angemeldeten Benutzers (einmal je Befehl gelesen).</summary>
    Task<WmsDeskLocationContext> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Angaben je Ort; ein unbekannter Ort steht als gelöscht und ohne Fach im Ergebnis.</summary>
    Task<IReadOnlyDictionary<Guid, WmsDeskLocationFacts>> GetFactsAsync(
        WmsDeskLocationContext context,
        IReadOnlyCollection<Guid> locationIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Die Fächer, die WR-94 als Quelle oder Ziel zulässt (Art 4, eingelagert, nicht gelöscht, unter einem WMS-Lagerhaus,
    /// im Sichtbereich), mit Platzcode und Pfad, nach Platzcode; leer gefiltert über <paramref name="onlyIds"/>.
    /// </summary>
    Task<IReadOnlyList<WmsDeskBin>> ListUsableBinsAsync(
        WmsDeskLocationContext context,
        IReadOnlyCollection<Guid>? onlyIds,
        CancellationToken cancellationToken);
}

/// <summary>Baum und Sichtbereich eines Aufrufs.</summary>
/// <param name="Tree">Baum der Lagerorte (ohne gelöschte).</param>
/// <param name="Scope">Sichtbereich des Benutzers.</param>
/// <param name="WmsWarehouseIds">Die Lagerhäuser mit dem Kennzeichen «WMS-Lagerhaus».</param>
public sealed record WmsDeskLocationContext(LocationTree Tree, WarehouseScope Scope, IReadOnlySet<Guid> WmsWarehouseIds);

/// <summary>Ein zulässiges Fach mit Platzcode (bzw. Pfad, wenn ein Kürzel fehlt) und Pfad.</summary>
public sealed record WmsDeskBin(Guid LocationId, string Code, string Path);

/// <summary>Umsetzung von <see cref="IWmsDeskLocations"/>.</summary>
public sealed class WmsDeskLocations(
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser,
    IWmsLocationAdmin locationAdmin,
    IWmsLocationCodes locationCodes)
    : IWmsDeskLocations
{
    /// <summary>Höchstens so viele Ids je Aufruf von <see cref="IWmsLocationCodes.GetAsync"/>.</summary>
    public const int CodeChunkSize = 500;

    /// <inheritdoc />
    public async Task<WmsDeskLocationContext> LoadAsync(CancellationToken cancellationToken)
    {
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var wmsWarehouses = await locationAdmin.ListWmsWarehouseIdsAsync(cancellationToken).ConfigureAwait(false);
        return new WmsDeskLocationContext(tree, scope, wmsWarehouses.ToHashSet());
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, WmsDeskLocationFacts>> GetFactsAsync(
        WmsDeskLocationContext context,
        IReadOnlyCollection<Guid> locationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(locationIds);
        var ids = locationIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var codes = await CodesAsync(ids, cancellationToken).ConfigureAwait(false);
        var result = new Dictionary<Guid, WmsDeskLocationFacts>(ids.Count);
        foreach (var id in ids)
        {
            var locationId = new StorageLocationId(id);
            var node = context.Tree.Find(locationId);
            var warehouse = node is null ? null : context.Tree.WarehouseOf(locationId);
            codes.TryGetValue(id, out var info);
            result[id] = new WmsDeskLocationFacts(
                id,
                info?.Display is { Length: > 0 } display ? display : node is null ? string.Empty : context.Tree.PathOf(locationId),
                node?.Kind == StorageLocationKind.Bin,
                warehouse is not null,
                node is null || info is null || info.IsDeleted,
                warehouse is not null && context.WmsWarehouseIds.Contains(warehouse.Id.Value),
                node is not null && context.Scope.CanSee(context.Tree, locationId));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeskBin>> ListUsableBinsAsync(
        WmsDeskLocationContext context,
        IReadOnlyCollection<Guid>? onlyIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var tree = context.Tree;
        var only = onlyIds?.ToHashSet();
        var bins = new List<LocationNode>();
        foreach (var node in tree.Nodes)
        {
            if (node.Kind != StorageLocationKind.Bin || (only is not null && !only.Contains(node.Id.Value)))
            {
                continue;
            }

            var warehouse = tree.WarehouseOf(node.Id);
            if (warehouse is not null && context.WmsWarehouseIds.Contains(warehouse.Id.Value) && context.Scope.CanSee(tree, node.Id))
            {
                bins.Add(node);
            }
        }

        if (bins.Count == 0)
        {
            return [];
        }

        var codes = await CodesAsync(bins.Select(node => node.Id.Value).ToList(), cancellationToken).ConfigureAwait(false);
        return bins
            .Where(node => !codes.TryGetValue(node.Id.Value, out var info) || !info.IsDeleted)
            .Select(node =>
            {
                var path = tree.PathOf(node.Id);
                var code = codes.TryGetValue(node.Id.Value, out var info) && info.Display.Length > 0 ? info.Display : path;
                return new WmsDeskBin(node.Id.Value, code, path);
            })
            .OrderBy(bin => bin.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(bin => bin.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(bin => bin.LocationId)
            .ToList();
    }

    // Platzcodes in Teilen von 500 (Primärschlüssel; WL liest die Ketten der Vorfahren).
    private async Task<Dictionary<Guid, WmsLocationCodeInfo>> CodesAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var codes = new Dictionary<Guid, WmsLocationCodeInfo>(ids.Count);
        foreach (var chunk in ids.Chunk(CodeChunkSize))
        {
            var found = await locationCodes.GetAsync(chunk, cancellationToken).ConfigureAwait(false);
            foreach (var (id, info) in found)
            {
                codes[id] = info;
            }
        }

        return codes;
    }
}
