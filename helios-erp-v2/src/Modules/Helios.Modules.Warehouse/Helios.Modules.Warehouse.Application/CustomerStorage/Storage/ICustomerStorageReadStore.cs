using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

/// <summary>
/// Lesesicht der Maske «Kundenlager» (Entwurf Kundenlager 8.4): Lagermiete-Zeilen (Art 2) eines Auftrags, ihre Güter,
/// Seiten der beiden Journale und der Auswahl, Auftrags-Ids aus den Güter-Kriterien der Suche und die Zeilen der
/// Lagerliste. Ohne Verfolgung, mit den Filtern des Modells (Mandant, nicht gelöscht); jede Abfrage ist begrenzt
/// (Seite, Blöcke zu 200 Ids oder <c>limit</c>) und läuft über einen Index. Umsetzung:
/// <c>W/Infrastructure/CustomerStorage/Storage/StorageReadStore.cs</c>.
/// </summary>
public interface ICustomerStorageReadStore
{
    /// <summary>Lagermiete-Zeilen (Konten der Art 2) des Auftrags, nach Etappe, Eingang und Id.</summary>
    Task<IReadOnlyList<StorageLineView>> ListOrderLinesAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Positionen des Auftrags, die schon eine Zeile haben (<c>customer_storage_positions</c>).</summary>
    Task<IReadOnlyList<Guid>> ListLinkedPositionIdsAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Alle nicht gelöschten Güter dieser Zeilen (an Lager oder nicht), nach Etiketten-Nr. und Nr.</summary>
    Task<IReadOnlyList<CustomerGood>> ListGoodsOfLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken cancellationToken);

    /// <summary>Eine Seite des Journals dieser Zeilen, nach Valuta und Zeitpunkt absteigend.</summary>
    Task<StoragePage<RentJournalEntry>> ListRentJournalPageAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>Das ganze Journal dieser Zeilen (Druck), nach Valuta und Zeitpunkt; höchstens <paramref name="limit"/> Zeilen.</summary>
    Task<IReadOnlyList<RentJournalEntry>> ListRentJournalAsync(IReadOnlyCollection<RentAccountLineId> lineIds, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Eine Seite des Güterjournals der Güter, die diesen Zeilen zugeordnet sind (A-KL-14), nach Etiketten-Nr., Nr. und
    /// Zeitpunkt absteigend.
    /// </summary>
    Task<StoragePage<StorageGoodsJournalRow>> ListGoodsJournalPageAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>Das ganze Journal dieser Güter (Druck, Stichtag), nach Zeitpunkt; höchstens <paramref name="limit"/> Zeilen.</summary>
    Task<IReadOnlyList<GoodsJournalEntry>> ListGoodsJournalAsync(IReadOnlyCollection<CustomerGoodId> goodIds, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// R-KL-20: eine Seite der Güter des Kunden, die nicht an Lager sind, mit Menge grösser als 0, nach Etiketten-Nr. und
    /// Nr.; <paramref name="search"/> trifft Etiketten-Nr. und Nr. genau sowie Beschreibung und Eigentümer als Teilwort.
    /// </summary>
    Task<StoragePage<CustomerGood>> ListSelectableGoodsPageAsync(
        Guid customerId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// Suche 5.1 (b): Aufträge der Lagermiete-Zeilen, denen ein Gut mit diesem Eigentümer (Teilwort) und dieser Nr.
    /// zugeordnet ist; höchstens <paramref name="limit"/> Ids.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindOrderIdsByGoodsAsync(string? owner, int? goodNumber, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Liste 12: Lagermiete-Zeilen (Art 2) mit Saldo ungleich 0, auch geschlossene, des Bereichs des Auftrags (leer:
    /// alle); höchstens <paramref name="limit"/> Zeilen.
    /// </summary>
    Task<IReadOnlyList<StorageLineView>> ListBalanceLinesAsync(Guid? departmentId, int limit, CancellationToken cancellationToken);

    /// <summary>Liste 12: Lagerorte der Güter an Lager dieser Zeilen.</summary>
    Task<IReadOnlyList<StoredGoodPlace>> ListStoredPlacesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken cancellationToken);
}

/// <summary>Lagermiete-Zeile mit dem Kunden ihres Kontos.</summary>
/// <param name="Line">Die Zeile (ohne Journal, nicht verfolgt).</param>
/// <param name="CustomerId">Kunde des Kontos.</param>
public sealed record StorageLineView(RentAccountLine Line, Guid CustomerId);

/// <summary>Eine Seite mit der Gesamtzahl.</summary>
/// <param name="Items">Zeilen der Seite.</param>
/// <param name="TotalCount">Zeilen insgesamt.</param>
public sealed record StoragePage<T>(IReadOnlyList<T> Items, int TotalCount);

/// <summary>Zeile des Güterjournals mit den Angaben ihres Guts.</summary>
public sealed record StorageGoodsJournalRow(GoodsJournalEntry Entry, string Description, int UniqueNumber, int? LabelNumber);

/// <summary>Ein Gut an Lager einer Zeile (Liste 12).</summary>
public sealed record StoredGoodPlace(RentAccountLineId LineId, StorageLocationId LocationId, int? LabelNumber, int UniqueNumber);
