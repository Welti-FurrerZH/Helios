using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Einschränkungen der Offertensuche (Suchdialog «suche Offerte»; Entwurf Offerte 2.1 und 8.1).
/// Alle Angaben gelten gemeinsam (UND); was fehlt, schränkt nicht ein.
/// </summary>
public sealed record OfferSearchCriteria
{
    /// <summary>
    /// Freie Suche: Jedes Wort muss in der Nummer, im Titel oder in Firma, Name oder Vorname einer
    /// Etappenadresse vorkommen (ohne Rücksicht auf Gross- und Kleinschreibung).
    /// </summary>
    public string? Text { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    /// <summary>Offertennr. von: Nummern ab dieser (Vergleich als Text, wie im Original); ohne «bis» genau diese.</summary>
    public string? NumberFrom { get; init; }

    /// <summary>Offertennr. bis.</summary>
    public string? NumberTo { get; init; }

    public DateOnly? DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }

    /// <summary>Nur diese Status.</summary>
    public IReadOnlyCollection<int>? StatusNumbers { get; init; }

    /// <summary>Nur Status bis und mit diesem Wert (z. B. 10 für «offen»; Dashboard).</summary>
    public int? StatusTo { get; init; }

    /// <summary>Sachbearbeiter, einer davon.</summary>
    public IReadOnlyCollection<Guid>? ClerkUserIds { get; init; }

    /// <summary>Berater/Vermittler.</summary>
    public Guid? ConsultantUserId { get; init; }

    /// <summary>Kundenadressen, eine davon («Kundenadresse» zum Ankreuzen).</summary>
    public IReadOnlyCollection<Guid>? AddressIds { get; init; }

    public Guid? CustomerId { get; init; }

    /// <summary>Referenz: kommt in der Referenz vor.</summary>
    public string? Reference { get; init; }

    /// <summary>Ladeadresse: kommt im Ort einer Ladeadresse (Typ 1) vor.</summary>
    public string? LoadingCity { get; init; }

    /// <summary>Abladeadresse: kommt im Ort einer Abladeadresse (Typ 2) vor.</summary>
    public string? UnloadingCity { get; init; }

    // Kriterien des Verkehrsträgers (Paket 3, Tabelle offer_carriers; ergänzt mit Paket 7). Wie im
    // Original muss ein und derselbe nicht gelöschte Verkehrsträger alle genannten erfüllen
    // (usp_QUOT_GetQuotationList.sql:155-163, :293-308).

    /// <summary>«Volumen»: ein Verkehrsträger mit genau diesem Volumen in m³ (Original: Gleichheit).</summary>
    public decimal? VolumeM3 { get; init; }

    /// <summary>«Verkehrsträger»: ein Verkehrsträger dieser Art (Typgruppe 1240).</summary>
    public int? CarrierTypeNumber { get; init; }

    /// <summary>«ETS Ort»: kommt im ETS-Ort eines Verkehrsträgers vor.</summary>
    public string? EtsCity { get; init; }

    /// <summary>«ETA Ort»: kommt im ETA-Ort eines Verkehrsträgers vor.</summary>
    public string? EtaCity { get; init; }
}

/// <summary>Eine Seite der Offertensuche und die Anzahl aller Treffer; die Offerten ohne Etappen.</summary>
public sealed record OfferSearchResult(IReadOnlyList<Offer> Items, int TotalCount);

/// <summary>
/// Zugriff auf Offerten. Implementierungen liefern nur Offerten des aktuellen Mandanten, die nicht
/// gelöscht sind, und laden eine Offerte immer mit ihren nicht gelöschten Etappen und Adressen.
/// </summary>
/// <remarks>
/// <see cref="IRepository{TEntity,TId}.GetByIdAsync"/> und <see cref="GetWithStagesAsync"/> liefern
/// dasselbe: die Offerte samt Etappen. Eine Offerte, die in dieser Sitzung neu angelegt und noch
/// nicht gespeichert ist (z. B. eine Kopie), finden beide ebenfalls.
/// </remarks>
public interface IOfferRepository : IRepository<Offer, OfferId>
{
    /// <summary>Die Offerte mit ihren nicht gelöschten Etappen und deren Adressen, zum Ändern.</summary>
    Task<Offer?> GetWithStagesAsync(OfferId id, CancellationToken ct);

    /// <summary>
    /// Sucht nicht gelöschte Offerten, sortiert nach Datum absteigend (wie
    /// <c>usp_QUOT_GetQuotationList</c>), dann Nummer absteigend und Id; nur zum Lesen, ohne Etappen.
    /// </summary>
    Task<OfferSearchResult> SearchAsync(OfferSearchCriteria criteria, int skip, int take, CancellationToken ct);

    /// <summary>
    /// Die höchste Folge der Nachfass-Kopien dieser Offerte, auch gelöschter; 0 ohne Kopie.
    /// </summary>
    Task<int> GetHighestFollowUpSequenceAsync(OfferId sourceId, CancellationToken ct);

    /// <summary>Gibt an, ob eine nicht gelöschte Nachfass-Kopie auf diese Offerte verweist (Löschverbot).</summary>
    Task<bool> HasFollowUpCopiesAsync(OfferId sourceId, CancellationToken ct);

    /// <summary>Gibt an, ob eine nicht gelöschte Offerte diese Währung verwendet (Löschsperre der Währung, C-004).</summary>
    Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken ct);
}

/// <summary>Zugriff auf das Journal der Offerten.</summary>
public interface IOfferEventRepository
{
    Task AddAsync(OfferEvent entry, CancellationToken ct);

    /// <summary>Die Einträge einer Offerte, die neuesten zuerst.</summary>
    Task<IReadOnlyList<OfferEvent>> ListByOfferAsync(OfferId offerId, CancellationToken ct);
}
