using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Einschränkungen der Auftragssuche (Entwurf Auftrag 8.3, <c>SearchOrders</c>; Original
/// <c>P/usp_ORDE_GetOrderList.sql</c>). Alle Angaben gelten gemeinsam (UND); was fehlt, schränkt
/// nicht ein.
/// </summary>
public sealed record OrderSearch
{
    /// <summary>
    /// Freie Suche: Jedes Wort muss im Titel oder in der Referenz des Kunden vorkommen (ohne
    /// Rücksicht auf Gross- und Kleinschreibung) oder der Auftragsnummer entsprechen.
    /// </summary>
    public string? Text { get; init; }

    public Guid? DepartmentId { get; init; }
    public Guid? BranchId { get; init; }

    /// <summary>Nur Aufträge mit einem dieser Status; leer oder <c>null</c> = alle.</summary>
    public IReadOnlyCollection<int>? StatusNumbers { get; init; }

    public Guid? CustomerId { get; init; }

    /// <summary>Kundenadresse (<c>intAddrID</c>).</summary>
    public Guid? AddressId { get; init; }

    public Guid? DossierId { get; init; }
    public Guid? QuotationId { get; init; }

    /// <summary>Sachbearbeiter.</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Berater oder Vermittler.</summary>
    public Guid? ExternalUserId { get; init; }

    public DateOnly? OrderDateFrom { get; init; }
    public DateOnly? OrderDateTo { get; init; }

    /// <summary>Mindestens eine Etappe mit «Datum von» ab diesem Tag (zusammen mit <see cref="TaskDateTo"/>: im Zeitraum).</summary>
    public DateOnly? TaskDateFrom { get; init; }

    /// <summary>Mindestens eine Etappe mit «Datum von» bis zu diesem Tag.</summary>
    public DateOnly? TaskDateTo { get; init; }
}

/// <summary>Eine Seite der Auftragssuche und die Anzahl aller Treffer.</summary>
public sealed record OrderSearchResult(IReadOnlyList<OrderEntry> Items, int TotalCount);

/// <summary>
/// Kriterien, mit denen das Dossier über Angaben seiner Aufträge sucht (Vertrag 2.4,
/// <c>FindDossierIdsByOrderCriteria</c>; Vertrag 2.6 <c>OrderDossierCriteria</c>). Alle Angaben
/// gelten gemeinsam für denselben Auftrag; Texte werden als Teil gesucht, ohne Rücksicht auf Gross-
/// und Kleinschreibung.
/// </summary>
public sealed record OrderDossierSearch
{
    public int? OrderNumberFrom { get; init; }
    public int? OrderNumberTo { get; init; }
    public string? OrderTitle { get; init; }

    /// <summary>Mindestens eine Etappe mit «Datum von» ab diesem Tag.</summary>
    public DateOnly? TaskDateFrom { get; init; }

    /// <summary>Mindestens eine Etappe mit «Datum von» bis zu diesem Tag.</summary>
    public DateOnly? TaskDateTo { get; init; }

    public string? CustomerReference { get; init; }

    /// <summary>Ein Verkehrsträger mit genau diesem Volumen in m³.</summary>
    public decimal? VolumeM3 { get; init; }

    /// <summary>Ein Verkehrsträger dieser Art.</summary>
    public int? CarrierType { get; init; }

    /// <summary>Ein Verkehrsträger mit diesem Abgangsort.</summary>
    public string? EtsCity { get; init; }

    /// <summary>Ein Verkehrsträger mit diesem Ankunftsort.</summary>
    public string? EtaCity { get; init; }

    /// <summary>Eine Ladeadresse einer Etappe in diesem Ort.</summary>
    public string? LoadingCity { get; init; }

    /// <summary>Eine Abladeadresse einer Etappe in diesem Ort.</summary>
    public string? UnloadingCity { get; init; }
}

/// <summary>Verknüpfung eines Auftrags mit seiner Offerte, für den Abgleich (Vertrag 2.4, <c>ReconcileQuotationLinks</c>).</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="QuotationId">Die Offerte.</param>
/// <param name="IsDeleted">Der Auftrag ist gelöscht.</param>
/// <param name="DeletedAt">Zeitpunkt der Löschung.</param>
public sealed record OrderQuotationLink(OrderEntryId OrderId, Guid QuotationId, bool IsDeleted, DateTimeOffset? DeletedAt);

/// <summary>Angaben der Aufträge eines Dossiers für dessen Abschlussdatum (Vertrag 2.4, <c>GetDossierOrderFacts</c>).</summary>
/// <param name="OrderCount">Anzahl nicht gelöschter Aufträge des Dossiers.</param>
/// <param name="LatestTaskDate">Spätestes «Datum von» ihrer nicht gelöschten Etappen; leer ohne Etappe.</param>
public sealed record OrderDossierFacts(int OrderCount, DateOnly? LatestTaskDate);

/// <summary>
/// Zugriff auf Aufträge. Implementierungen liefern nur Aufträge des aktuellen Mandanten; gelöschte
/// nur dort, wo es ausdrücklich steht.
/// </summary>
public interface IOrderEntryRepository : IRepository<OrderEntry, OrderEntryId>
{
    /// <summary>
    /// Sucht nicht gelöschte Aufträge, sortiert nach Auftragsnummer und Id (Original:
    /// <c>ORDER BY intOrderNo</c>), und liefert die verlangte Seite; nur zum Lesen.
    /// </summary>
    Task<OrderSearchResult> SearchAsync(OrderSearch criteria, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>Alle nicht gelöschten Aufträge mit dieser <c>DossierId</c>, samt Unteraufträgen, nach Nummer; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderEntry>> ListByDossierAsync(Guid dossierId, CancellationToken cancellationToken = default);

    /// <summary>Alle nicht gelöschten Aufträge mit dieser <c>QuotationId</c>, nach Nummer; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderEntry>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default);

    /// <summary>Die nicht gelöschten Aufträge mit diesen Ids in einer Abfrage; unbekannte fehlen; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderEntry>> ListByIdsAsync(IReadOnlyCollection<OrderEntryId> ids, CancellationToken cancellationToken = default);

    /// <summary>Gibt es einen nicht gelöschten Auftrag mit dieser Nummer?</summary>
    Task<bool> ExistsNumberAsync(int number, CancellationToken cancellationToken = default);

    /// <summary>
    /// Alle nicht gelöschten Unteraufträge dieses Auftrags über alle Ebenen (Vertrag 2.4,
    /// <c>MoveOrderToDossier</c>), zum Ändern verfolgt. Ein Kreis in den Verweisen bricht die Suche ab,
    /// ohne einen Auftrag zweimal zu liefern.
    /// </summary>
    Task<IReadOnlyList<OrderEntry>> ListSubOrdersAsync(OrderEntryId parentId, CancellationToken cancellationToken = default);

    /// <summary>Ein Auftrag des Mandanten, auch wenn er gelöscht ist; nur zum Lesen.</summary>
    Task<OrderEntry?> FindIncludingDeletedAsync(OrderEntryId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Für den Abgleich mit der Offerte: alle nicht gelöschten Aufträge mit Offerte und alle seit
    /// <paramref name="deletedSince"/> gelöschten Aufträge mit Offerte.
    /// </summary>
    Task<IReadOnlyList<OrderQuotationLink>> ListQuotationLinksAsync(DateTimeOffset deletedSince, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ids der Dossiers mit mindestens einem nicht gelöschten Auftrag, der alle Kriterien erfüllt;
    /// höchstens <paramref name="limit"/> Ids (der Aufrufer verlangt «Limit + 1», um «mehr» zu
    /// erkennen), sortiert nach Id.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindDossierIdsAsync(OrderDossierSearch criteria, int limit, CancellationToken cancellationToken = default);

    /// <summary>Anzahl Aufträge und spätestes Etappendatum eines Dossiers (Vertrag 2.4, <c>GetDossierOrderFacts</c>).</summary>
    Task<OrderDossierFacts> GetDossierFactsAsync(Guid dossierId, CancellationToken cancellationToken = default);

    /// <summary>Verwendet ein nicht gelöschter Auftrag diese Währung? (Vertrag V-14, <c>IsCurrencyUsed</c>).</summary>
    Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken cancellationToken = default);
}
