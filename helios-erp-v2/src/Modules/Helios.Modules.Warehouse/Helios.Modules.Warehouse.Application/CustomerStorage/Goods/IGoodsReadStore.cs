using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>
/// Lesesicht der Maske «Güter» (ohne Verfolgung, je Kunde und über Indizes; Umsetzung
/// <c>Infrastructure/CustomerStorage/Goods/GoodsReadStore</c>).
/// </summary>
public interface IGoodsReadStore
{
    /// <summary>
    /// R-KL-34: Güter des Kunden, gesucht in Etiketten-Nr., Nr. (eine ganze Zahl genau), Beschreibung und Eigentümer
    /// (Teiltext ohne Gross-/Kleinschreibung), sortiert nach Etiketten-Nr. (leere zuletzt), dann Nr.; eine Seite und
    /// die Gesamtzahl.
    /// </summary>
    Task<CustomerGoodsPage> SearchAsync(Guid customerId, string? search, int page, int pageSize, CancellationToken ct = default);

    /// <summary>Ein nicht gelöschtes Gut; <c>null</c>, wenn es fehlt.</summary>
    Task<CustomerGood?> FindAsync(CustomerGoodId id, CancellationToken ct = default);

    /// <summary>Nicht gelöschte Güter nach Id (über den Primärschlüssel, in Blöcken zu höchstens 200 Ids).</summary>
    Task<IReadOnlyList<CustomerGood>> ListByIdsAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default);

    /// <summary>
    /// Güterliste (5.8): Güter des Kunden nach Etiketten-Nr., dann Nr.; höchstens <paramref name="maxRows"/> Zeilen
    /// (eine mehr als erlaubt zeigt die Überschreitung).
    /// </summary>
    Task<IReadOnlyList<CustomerGood>> ListForPrintAsync(Guid customerId, int maxRows, CancellationToken ct = default);

    /// <summary>Auftrag der Lagermiete-Zeilen (nicht gelöschte Zeilen; in Blöcken zu höchstens 200 Ids).</summary>
    Task<IReadOnlyDictionary<RentAccountLineId, GoodsLineOrder>> OrdersOfLinesAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        CancellationToken ct = default);
}

/// <summary>Eine Seite der Güter und die Gesamtzahl der Treffer.</summary>
/// <param name="Goods">Güter der Seite (nicht verfolgt).</param>
/// <param name="TotalCount">Treffer über alle Seiten.</param>
public sealed record CustomerGoodsPage(IReadOnlyList<CustomerGood> Goods, int TotalCount);

/// <summary>Auftrag einer Lagermiete-Zeile.</summary>
/// <param name="OrderId">Auftrag.</param>
/// <param name="OrderNumber">Auftrags-Nr.</param>
public sealed record GoodsLineOrder(Guid OrderId, int OrderNumber);
