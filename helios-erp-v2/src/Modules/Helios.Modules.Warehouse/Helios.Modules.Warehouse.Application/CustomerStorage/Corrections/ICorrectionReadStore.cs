using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;

/// <summary>
/// Lesesicht der Korrektur (ohne Verfolgung, über Indizes; Umsetzung
/// <c>Infrastructure/CustomerStorage/Corrections/CorrectionReadStore</c>).
/// </summary>
public interface ICorrectionReadStore
{
    /// <summary>
    /// R-KL-40: nicht gelöschte Güter mit nicht gelöschter Lagermiete-Zeile nach dem Filter, sortiert nach
    /// Etiketten-Nr. (leere zuletzt), dann Nr.; eine Seite und die Gesamtzahl.
    /// </summary>
    Task<CorrectionGoodsPage> SearchAsync(CorrectionGoodsFilter filter, int page, int pageSize, CancellationToken ct = default);

    /// <summary>Nicht gelöschte Güter (höchstens 200 Ids).</summary>
    Task<IReadOnlyList<CustomerGood>> ListGoodsAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default);

    /// <summary>Nicht gelöschte Lagermiete-Zeilen nicht gelöschter Aufträge (in Blöcken zu höchstens 200 Ids).</summary>
    Task<IReadOnlyList<CorrectionLine>> ListLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default);

    /// <summary>
    /// Journal der Güter (je Gut neueste zuerst); höchstens <paramref name="maxRows"/> Zeilen (eine mehr als erlaubt
    /// zeigt die Überschreitung).
    /// </summary>
    Task<IReadOnlyList<GoodsJournalEntry>> ListJournalAsync(IReadOnlyCollection<CustomerGoodId> goodIds, int maxRows, CancellationToken ct = default);
}

/// <summary>Filter der Suche (R-KL-40).</summary>
/// <param name="DepartmentId">Bereich der Zeile.</param>
/// <param name="BranchId">Sparte der Zeile.</param>
/// <param name="CustomerId">Kunde des Guts; mit Auftrags-Nr. gilt der Kunde des Kontos der Zeile.</param>
/// <param name="OrderNumber">Auftrags-Nr. der Zeile (nicht gelöschter Auftrag).</param>
public sealed record CorrectionGoodsFilter(Guid? DepartmentId, Guid? BranchId, Guid? CustomerId, int? OrderNumber);

/// <summary>Eine Seite der Treffer und die Gesamtzahl.</summary>
/// <param name="Goods">Güter der Seite (nicht verfolgt).</param>
/// <param name="TotalCount">Treffer über alle Seiten.</param>
public sealed record CorrectionGoodsPage(IReadOnlyList<CustomerGood> Goods, int TotalCount);

/// <summary>Eine Lagermiete-Zeile für die Summen je Auftrag und Artikel.</summary>
/// <param name="Id">Zeile.</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="OrderNumber">Auftrags-Nr.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="DossierNumber">Dossier-Nr.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="ReturnedQuantity">Rücknahme.</param>
public sealed record CorrectionLine(
    RentAccountLineId Id,
    Guid OrderId,
    Guid ItemId,
    int OrderNumber,
    DateOnly OrderDate,
    long? DossierNumber,
    decimal Quantity,
    decimal ReturnedQuantity);
