namespace Helios.Modules.Order.Application.Orders;

// Datensätze der Angebote des Auftrags an andere Module (Geschäftskern-Vertrag 2.4 und 2.6). Sie
// tragen Ids und eigene Felder, keine Namen aus fremden Modulen und keine Beträge (Vertrag 2.1, K-1).

/// <summary>
/// Kurzangabe eines Auftrags für das Dossier und die Oberfläche der Offerte (Vertrag 2.6;
/// <c>ListOrdersOfDossier</c>, <c>ListOrdersOfQuotation</c>).
/// </summary>
/// <param name="Id">Id des Auftrags.</param>
/// <param name="Number">Auftragsnummer.</param>
/// <param name="Title">Titel.</param>
/// <param name="Status">Status des Kopfs (Liste 1092).</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Debitor (nur die Id; den Namen holt der Aufrufer gebündelt, K-2).</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="QuotationId">Offerte, aus der der Auftrag entstand.</param>
/// <param name="ParentOrderId">Hauptauftrag eines Unterauftrags.</param>
/// <param name="TaskCount">Anzahl nicht gelöschter Etappen.</param>
/// <param name="Version">Versionsmarke des Kopfs; das Dossier sendet sie beim Löschen mit (Vertrag 2.3).</param>
/// <param name="IsDeleted">Gelöscht (K-4); die Listen liefern nur nicht gelöschte Aufträge.</param>
public sealed record OrderSummaryDto(
    Guid Id,
    int Number,
    string Title,
    int Status,
    DateOnly OrderDate,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? DossierId,
    Guid? QuotationId,
    Guid? ParentOrderId,
    int TaskCount,
    uint Version,
    bool IsDeleted);

/// <summary>
/// Kriterien, mit denen das Dossier über Angaben seiner Aufträge sucht (Vertrag 2.6,
/// <c>FindDossierIdsByOrderCriteria</c>). Alle Angaben gelten gemeinsam für denselben Auftrag; leere
/// Angaben schränken nicht ein.
/// </summary>
/// <param name="OrderNumberFrom">Auftragsnummer ab.</param>
/// <param name="OrderNumberTo">Auftragsnummer bis.</param>
/// <param name="OrderTitle">Teil des Titels.</param>
/// <param name="TaskDateFrom">Eine Etappe mit «Datum von» ab diesem Tag.</param>
/// <param name="TaskDateTo">Eine Etappe mit «Datum von» bis zu diesem Tag.</param>
/// <param name="CustomerReference">Teil der Referenz des Kunden.</param>
/// <param name="VolumeM3">Ein Verkehrsträger mit genau diesem Volumen in m³.</param>
/// <param name="CarrierType">Ein Verkehrsträger dieser Art (Liste 1240).</param>
/// <param name="EtsCity">Ein Verkehrsträger mit diesem Abgangsort.</param>
/// <param name="EtaCity">Ein Verkehrsträger mit diesem Ankunftsort.</param>
/// <param name="LoadingCity">Eine Ladeadresse einer Etappe in diesem Ort.</param>
/// <param name="UnloadingCity">Eine Abladeadresse einer Etappe in diesem Ort.</param>
public sealed record OrderDossierCriteria(
    int? OrderNumberFrom,
    int? OrderNumberTo,
    string? OrderTitle,
    DateOnly? TaskDateFrom,
    DateOnly? TaskDateTo,
    string? CustomerReference,
    decimal? VolumeM3,
    int? CarrierType,
    string? EtsCity,
    string? EtaCity,
    string? LoadingCity,
    string? UnloadingCity);

/// <summary>
/// Angaben der Aufträge eines Dossiers für dessen Abschlussdatum (Vertrag 2.4,
/// <c>GetDossierOrderFacts</c>; DE R-26).
/// </summary>
/// <param name="OrderCount">Anzahl nicht gelöschter Aufträge.</param>
/// <param name="LatestTaskDate">Spätestes «Datum von» ihrer nicht gelöschten Etappen; leer ohne Etappe.</param>
public sealed record DossierOrderFactsDto(int OrderCount, DateOnly? LatestTaskDate);

/// <summary>
/// Was die Maske «Auftrag» von Dossier und Offerte nutzen kann (Vertrag 1.1, M-7; 2.4
/// <c>GetOrderCapabilities</c>). Die Oberfläche blendet aus, was nicht verfügbar ist.
/// </summary>
/// <param name="Dossiers">Das Dossier ist angeschlossen (Port P-2): «Neu» läuft über das Dossier.</param>
/// <param name="Quotations">Die Offerte ist angeschlossen (Port P-1): ein Auftrag lässt sich aus einer Offerte anlegen.</param>
public sealed record OrderCapabilitiesDto(bool Dossiers, bool Quotations);

/// <summary>Ergebnis des Abgleichs mit der Offerte (Vertrag 2.4, <c>ReconcileQuotationLinks</c>).</summary>
/// <param name="Marked">Nachgemeldete Aufträge (<c>MarkOfferOrdered</c>).</param>
/// <param name="Released">Gemeldete Löschungen (<c>ReleaseOfferOrder</c>).</param>
/// <param name="Failed">Meldungen, die gescheitert sind; der nächste Lauf versucht sie wieder.</param>
public sealed record ReconcileQuotationLinksResult(int Marked, int Released, int Failed);
