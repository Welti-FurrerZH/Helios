using System.Linq.Expressions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Order.Application.Integration.CustomerStorage;

/// <summary>
/// Datenzugriff der Abfragen für das Kundenlager (Entwurf Kundenlager 6.2, 8.3; Paket LZ der Lager-Welle
/// W2). Je Abfrage eine Methode, ohne Verfolgung der Zeilen, im Mandanten des Benutzers.
/// </summary>
/// <remarks>
/// Umsetzung: <c>…Order.Infrastructure/Persistence/CustomerStorage/OrderCustomerStorageStore.cs</c>,
/// eingetragen mit <c>services.AddOrderCustomerStorage();</c>. Die Suche prüft «hat Lagermiete-Position»
/// über den Teilindex <c>ix_order_positions_warehouse_rent</c> (<c>order_id</c>, nur Lagermiete, nicht
/// gelöscht); Listen nach Ids nehmen höchstens 200 Aufträge über den Primärschlüssel bzw. den Index auf
/// <c>order_id</c>.
/// </remarks>
public interface IOrderCustomerStorageStore
{
    /// <summary>
    /// Nicht gelöschte Aufträge mit mindestens einer nicht gelöschten Lagermiete-Position, nach
    /// Auftragsdatum absteigend und Auftragsnummer, seitenweise.
    /// </summary>
    /// <param name="criteria">Die geprüften Einschränkungen.</param>
    /// <param name="page">Seite ab 1.</param>
    /// <param name="pageSize">Zeilen je Seite (1 bis 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<PagedResult<StorageRentOrderDto>> SearchOrdersAsync(StorageRentOrderCriteria criteria, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Aufträge, auch gelöschte; unbekannte Ids fehlen.</summary>
    /// <param name="orderIds">Die Aufträge (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<StorageRentOrderDto>> ListOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Lagermiete-Positionen der Aufträge, auch gelöschte; nach Auftrag, Etappennummer und Reihenfolge.
    /// </summary>
    /// <param name="orderIds">Die Aufträge (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<StorageRentPositionDto>> ListPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// Geprüfte Einschränkungen der Suche. Leer (<c>null</c>) = ohne Einschränkung; eine leere Liste findet
/// nichts. Grenzen gelten einschliesslich.
/// </summary>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="OrderNumberMin">Kleinste Auftragsnummer.</param>
/// <param name="OrderNumberMax">Grösste Auftragsnummer.</param>
/// <param name="TaskDateMin">Frühestes «Datum von» irgendeiner nicht gelöschten Etappe.</param>
/// <param name="TaskDateMax">Spätestes «Datum von» derselben Etappe.</param>
/// <param name="TitleContains">Teiltext des Titels (ohne Gross/Klein; Platzhalter gelten als Zeichen).</param>
/// <param name="DossierIds">Dossiers des Auftrags.</param>
/// <param name="CustomerIds">Debitoren des Auftrags.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter des Auftrags.</param>
/// <param name="ExternalUserId">Berater/Vermittler des Auftrags.</param>
/// <param name="OrderIds">Aufträge.</param>
public sealed record StorageRentOrderCriteria(
    Guid? DepartmentId = null,
    Guid? BranchId = null,
    int? OrderNumberMin = null,
    int? OrderNumberMax = null,
    DateOnly? TaskDateMin = null,
    DateOnly? TaskDateMax = null,
    string? TitleContains = null,
    IReadOnlyCollection<Guid>? DossierIds = null,
    IReadOnlyCollection<Guid>? CustomerIds = null,
    Guid? ResponsibleUserId = null,
    Guid? ExternalUserId = null,
    IReadOnlyCollection<Guid>? OrderIds = null)
{
    /// <summary>Eine der Listen ist leer: Die Suche findet nichts.</summary>
    public bool FindsNothing => DossierIds is { Count: 0 } || CustomerIds is { Count: 0 } || OrderIds is { Count: 0 };
}

/// <summary>Was eine Lagermiete-Position ist (Entwurf Kundenlager R-KL-10).</summary>
public static class StorageRentPositionRules
{
    /// <summary>Gruppenart «Miete».</summary>
    public const int RentGroupType = 3;

    /// <summary>
    /// Lagermiete: Gruppenart 3 mit Kennzeichen (<c>PriceLineKind.WarehouseRent</c>), wie im Original
    /// <c>IGR.intType = 3 AND IGR.IsWarehouseRent = 1</c> (hier aus der Momentaufnahme der Position).
    /// </summary>
    public static Expression<Func<OrderPosition, bool>> IsStorageRentPosition { get; } = position =>
        position.IsWarehouseRent && position.GroupTypeNumber == RentGroupType;
}
