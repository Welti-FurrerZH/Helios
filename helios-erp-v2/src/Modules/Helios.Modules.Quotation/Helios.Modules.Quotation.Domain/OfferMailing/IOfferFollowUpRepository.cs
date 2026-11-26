using Helios.Modules.Quotation.Domain.Offers;

namespace Helios.Modules.Quotation.Domain.OfferMailing;

/// <summary>
/// Zugriff auf Ausgang und Protokoll des Nachfassens und auf die Kandidaten eines Laufs.
/// Implementierungen liefern nur Zeilen des aktuellen Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IOfferFollowUpRepository
{
    Task AddAsync(OfferFollowUp entry, CancellationToken ct);

    /// <summary>Ein Eintrag zum Ändern (verfolgt).</summary>
    Task<OfferFollowUp?> GetByIdAsync(OfferFollowUpId id, CancellationToken ct);

    /// <summary>
    /// Die Einträge, die neuesten zuerst, nur zum Lesen. Mit <paramref name="offerId"/> nur jene, in
    /// denen die Offerte nachgefasst wurde oder die Kopie ist.
    /// </summary>
    Task<IReadOnlyList<OfferFollowUp>> ListAsync(OfferId? offerId, int take, CancellationToken ct);

    /// <summary>
    /// Die offenen Einträge mit weniger als <paramref name="maxAttempts"/> Versuchen, die ältesten
    /// zuerst, zum Ändern (verfolgt).
    /// </summary>
    Task<IReadOnlyList<OfferFollowUp>> ListPendingAsync(int maxAttempts, int take, CancellationToken ct);

    /// <summary>
    /// Die Ids der Offerten, die für einen Lauf in Frage kommen: Status 1, nicht gelöscht, nicht
    /// umgewandelt, nach <paramref name="createdAfter"/> erstellt, Offertdatum bis und mit
    /// <paramref name="offerDateUpTo"/>; nach Offertdatum und Nummer. Die übrigen Bedingungen
    /// (Bereich, Tage der Nachfass-Gruppe, E-Mail) prüft <see cref="OfferFollowUpRules"/>.
    /// </summary>
    Task<IReadOnlyList<OfferId>> ListCandidateIdsAsync(DateOnly offerDateUpTo, DateTimeOffset createdAfter, int take, CancellationToken ct);
}
