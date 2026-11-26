using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>
/// Zugriff auf die Verkehrsträger der Offerten. Ein Verkehrsträger wird immer mit seinen nicht
/// gelöschten Kalkulationszeilen, deren Etappen und seinen Summen geladen; gelöschte Verkehrsträger
/// und solche anderer Mandanten sind unsichtbar.
/// </summary>
public interface IOfferCarrierRepository : IRepository<OfferCarrier, OfferCarrierId>
{
    /// <summary>Die Verkehrsträger einer Offerte zum Ändern, nach Sortierung.</summary>
    Task<IReadOnlyList<OfferCarrier>> ListByOfferAsync(OfferId offerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Verkehrsträger einer Offerte nur zum Lesen, nach Sortierung. Was der Aufrufer daran
    /// rechnet, wird nie gespeichert.
    /// </summary>
    Task<IReadOnlyList<OfferCarrier>> ListByOfferForReadingAsync(OfferId offerId, CancellationToken cancellationToken = default);
}
