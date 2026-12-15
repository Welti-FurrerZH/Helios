using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>
/// Lesesicht der Lagerkunden (Paket WS): ohne Verfolgung, über die Indizes der Tabellen (Kern 3.13), geblättert bzw.
/// begrenzt. Umsetzung <c>W/Infrastructure/Wms/Clients/WmsClientReadStore.cs</c>.
/// </summary>
public interface IWmsClientReadStore
{
    /// <summary>Eine Seite der Lagerkunden nach Nummer; eine ganze Zahl trifft die Nummer genau, Text Kürzel und Name.</summary>
    Task<WmsClientPage> SearchAsync(string? search, bool includeDeleted, int skip, int take, CancellationToken ct);

    /// <summary>Ein Lagerkunde des Mandanten, auch gelöscht.</summary>
    Task<WmsClient?> FindAsync(Guid clientId, CancellationToken ct);

    /// <summary>Mehrere Lagerkunden des Mandanten, auch gelöschte (Blöcke zu 200).</summary>
    Task<IReadOnlyList<WmsClient>> ListByIdsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken ct);

    /// <summary>Lagerkunde nach Altschlüssel, auch gelöscht.</summary>
    Task<WmsClient?> FindByLegacyIdAsync(int legacyId, CancellationToken ct);

    /// <summary>Aktive, nicht gelöschte Lagerkunden mit Kürzel, nach Kürzel (Geräteauswahl).</summary>
    Task<IReadOnlyList<WmsClient>> ListForDevicesAsync(int maxRows, CancellationToken ct);

    /// <summary>Ids der nicht gelöschten Lagerkunden eines betreuenden Bereichs.</summary>
    Task<IReadOnlyList<Guid>> ListIdsOfDepartmentAsync(Guid departmentId, CancellationToken ct);

    /// <summary>Die nicht gelöschten Sparten eines Lagerkunden nach Nummer.</summary>
    Task<IReadOnlyList<WmsClientBranch>> ListBranchesAsync(Guid clientId, CancellationToken ct);

    /// <summary>Ein Kundenartikel des Lagerkunden hat Bestand (WR-04).</summary>
    Task<bool> HasStockAsync(Guid clientId, CancellationToken ct);

    /// <summary>Der Lagerkunde hat offene Kundenartikel-Zeilen (Stand unter 25) nicht gelöschter WMS-Aufträge (WR-04).</summary>
    Task<bool> HasOpenLinesAsync(Guid clientId, CancellationToken ct);

    /// <summary>Auf der Sparte stehen nicht gelöschte WMS-Aufträge (WR-03).</summary>
    Task<bool> BranchHasOrdersAsync(Guid clientId, Guid branchId, CancellationToken ct);

    /// <summary>Die Distanz gehört dem Lagerkunden und ist nicht gelöscht (WR-70).</summary>
    Task<bool> DistanceBelongsToAsync(Guid clientId, Guid distanceId, CancellationToken ct);
}

/// <summary>Eine Seite der Lagerkunden.</summary>
public sealed record WmsClientPage(IReadOnlyList<WmsClient> Clients, int TotalCount);
