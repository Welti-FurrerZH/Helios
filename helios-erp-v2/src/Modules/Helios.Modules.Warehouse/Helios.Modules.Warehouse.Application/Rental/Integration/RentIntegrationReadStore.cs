using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.Rental.Integration;

/// <summary>
/// Lesesicht des Mietkontos für die Angebote an andere Module, den Vertrag <see cref="IRentLedger"/> und
/// die Nachtläufe (Entwurf «Mietkonto» 8.1 «M3», Gesamtplan 4.2 «MA»). Liest ohne Verfolgung, nur nicht
/// gelöschte Konten und Positionen des Mandanten (Filter des Modells), und liefert Ids, Mengen und Daten;
/// Namen holen die Aufrufer gebündelt über die Ports.
/// </summary>
/// <remarks>
/// Jede Abfrage ist auf Aufträge, Artikel, eine Lagerbewegung oder die Merkmale eines Nachtlaufs begrenzt
/// und läuft über einen Index von <c>rent_account_lines</c> bzw. <c>rent_journal_entries</c> (Entwurf 3.6).
/// </remarks>
public interface IRentIntegrationReadStore
{
    /// <summary>
    /// Offene Mietmengen eines Auftrags (Gesamtplan 3.3, LE R-L31, ME R-03): nicht geschlossene Positionen
    /// von Konten der Art «Miete» mit Saldo &gt; 0, nach Eingang.
    /// </summary>
    Task<IReadOnlyList<OpenRentQuantity>> ListOpenRentQuantitiesAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Die Positionen, die schon eine Journalzeile einer dieser Lagerbewegungen tragen (R-04, wiederholbar),
    /// über alle Positionen, auch geschlossene; höchstens 200 Bewegungen je Aufruf.
    /// </summary>
    Task<IReadOnlyList<RentMovementLineRow>> ListLinesWithMovementsAsync(IReadOnlyCollection<Guid> movementIds, CancellationToken cancellationToken);

    /// <summary>
    /// Die jüngste nicht geschlossene Position zu Konto, Artikel und Etappe (Ziel einer Lieferung, R-02);
    /// <c>null</c>, wenn es keine gibt.
    /// </summary>
    Task<Guid?> FindOpenDeliveryLineIdAsync(Guid accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken);

    /// <summary>
    /// Quelle der Mietperioden (R-30): alle nicht geschlossenen Positionen beider Kontoarten dieser
    /// Aufträge mit ihrem Journal.
    /// </summary>
    Task<IReadOnlyList<RentPeriodSourceRow>> ListPeriodSourcesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>
    /// Anzahl offener Mietartikel dieser Aufträge (R-43): nicht geschlossen, Menge &gt; Rücknahme, ohne
    /// Lagermiete.
    /// </summary>
    Task<int> CountOpenRentItemsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>Hat der Auftrag offene Güter (R-44): nicht geschlossen, Menge ≠ Rücknahme, beide Kontoarten.</summary>
    Task<bool> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Menge beim Kunden je Artikel (R-06): Summe der Salden aller nicht gelöschten Positionen.</summary>
    Task<IReadOnlyList<RentItemQuantityRow>> SumBalancesByItemAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// Kandidaten des Laufs «automatisch schliessen» (R-46): Positionen mit Auftragsposition, Artikel der
    /// Art 3 ohne Lagermiete und ohne Seriennummer, Saldo &gt; 0, auch geschlossene; höchstens
    /// <paramref name="limit"/> Ids.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListAutoCloseCandidateIdsAsync(int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Positionen für die Einträge «Bestand» des Mietverlaufs (R-51): nicht geschlossen, Art 3 ohne
    /// Lagermiete, Saldo &gt; 0, mit Auftragsposition; höchstens <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<RentHistoryLineRow>> ListHistoryBalanceLinesAsync(int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Journalzeilen für die Einträge «Verkauf» des Mietverlaufs (R-52): Eintragsart «Verkauf» oder
    /// «automatische Rücknahme», noch nicht im Verlauf, Position geschlossen und ausgeglichen, Art 3 ohne
    /// Lagermiete; höchstens <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<RentHistorySaleRow>> ListHistorySalesAsync(int limit, CancellationToken cancellationToken);
}

/// <summary>Eine Position als Quelle der Mietperioden (R-30 bis R-37).</summary>
/// <param name="LineId">Position.</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="ItemId">Mietartikel.</param>
/// <param name="OrderNumber">Anzeigekopie, nur zum Sortieren.</param>
/// <param name="TaskNumber">Anzeigekopie, nur zum Sortieren.</param>
/// <param name="IsWarehouseRent">Lagermiete (Raster Monat statt Halbmonat, R-33).</param>
/// <param name="EnteredAt">Eingang der Position.</param>
/// <param name="LegacyBilledThrough">Fakturiert bis im Altsystem (7.4).</param>
/// <param name="LastInvoicedThrough">Fakturiert bis laut Nachmeldung der Rechnung (R-40).</param>
/// <param name="Movements">Das Journal der Position.</param>
/// <param name="FixedPricePerPeriod">«Festpreis je Periode» der Position (Reg. C-091), sonst <c>null</c>.</param>
public sealed record RentPeriodSourceRow(
    Guid LineId,
    Guid OrderId,
    Guid TaskId,
    Guid ItemId,
    int OrderNumber,
    int TaskNumber,
    bool IsWarehouseRent,
    DateTimeOffset EnteredAt,
    DateOnly? LegacyBilledThrough,
    DateOnly? LastInvoicedThrough,
    IReadOnlyList<RentJournalMovementRow> Movements,
    decimal? FixedPricePerPeriod = null);

/// <summary>Eine Journalzeile, wie die Periodenrechnung sie braucht.</summary>
/// <param name="ValueDate">Valuta.</param>
/// <param name="MoveType">Lieferung oder Rücknahme (Liste 1009).</param>
/// <param name="Quantity">Menge wie gespeichert (die Richtung steht in <paramref name="MoveType"/>).</param>
public sealed record RentJournalMovementRow(DateOnly ValueDate, RentMoveType MoveType, decimal Quantity);

/// <summary>Eine schon gebuchte Lagerbewegung und die Position, auf der sie steht (R-04).</summary>
/// <param name="MovementId">Lagerbewegung.</param>
/// <param name="LineId">Position.</param>
public sealed record RentMovementLineRow(Guid MovementId, Guid LineId);

/// <summary>Menge beim Kunden eines Artikels (R-06).</summary>
public sealed record RentItemQuantityRow(Guid ItemId, decimal Quantity);

/// <summary>Eine Position für den Eintrag «Bestand» des Mietverlaufs (R-51).</summary>
/// <param name="LineId">Position.</param>
/// <param name="CustomerId">Kunde des Kontos.</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="PositionId">Auftragsposition der ersten Lieferung.</param>
/// <param name="ItemId">Mietartikel.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="ReturnedQuantity">Rücknahme.</param>
/// <param name="DossierNumber">Anzeigekopie der Dossiernummer (Rückfall, wenn die Namen fehlen).</param>
/// <param name="OrderNumber">Anzeigekopie der Auftragsnummer (Rückfall, wenn der Auftrag die Etappe nicht mehr kennt).</param>
/// <param name="DepartmentId">Anzeigekopie des Bereichs (Rückfall).</param>
/// <param name="BranchId">Anzeigekopie der Sparte (Rückfall).</param>
public sealed record RentHistoryLineRow(
    Guid LineId,
    Guid CustomerId,
    Guid OrderId,
    Guid TaskId,
    Guid? PositionId,
    Guid ItemId,
    decimal Quantity,
    decimal ReturnedQuantity,
    long? DossierNumber,
    int OrderNumber,
    Guid DepartmentId,
    Guid? BranchId);

/// <summary>Eine Journalzeile «Verkauf» oder «automatische Rücknahme» für den Mietverlauf (R-52).</summary>
/// <param name="EntryId">Journalzeile.</param>
/// <param name="Line">Ihre Position.</param>
/// <param name="Quantity">Menge der Journalzeile.</param>
/// <param name="ValueDate">Valuta der Journalzeile.</param>
/// <param name="PositionId">
/// Auftragsposition der Journalzeile (beim Verkauf die Verkaufsposition); nur zur Auskunft, der Preis des Eintrags
/// kommt wie im Original aus der Auftragsposition der Mietkonto-Position (<see cref="RentHistoryLineRow.PositionId"/>).
/// </param>
public sealed record RentHistorySaleRow(Guid EntryId, RentHistoryLineRow Line, decimal Quantity, DateOnly ValueDate, Guid? PositionId);
