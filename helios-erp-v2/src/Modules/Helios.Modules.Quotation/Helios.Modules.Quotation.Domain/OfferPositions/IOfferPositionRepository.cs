using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>
/// Zugriff auf die Positionen der Offerten. Liefert nur Positionen des aktuellen Mandanten, die
/// nicht gelöscht sind.
/// </summary>
public interface IOfferPositionRepository : IRepository<OfferPosition, OfferPositionId>
{
    /// <summary>
    /// Alle nicht gelöschten Positionen einer Offerte, verfolgt (änderbar), nach Etappe und
    /// Reihenfolge. Enthält auch Positionen, die in dieser Anfrage hinzugefügt und noch nicht
    /// gespeichert wurden, und lässt die in dieser Anfrage gelöschten weg: Die Rechnung der
    /// Offerte sieht damit immer den Stand, der gespeichert wird.
    /// </summary>
    Task<IReadOnlyList<OfferPosition>> ListByOfferAsync(OfferId id, CancellationToken ct);
}

/// <summary>Zugriff auf die Summen der Offerten (eine Zeile je Offerte).</summary>
public interface IOfferTotalsRepository : IRepository<OfferTotals, OfferTotalsId>
{
    /// <summary>Die Summen mehrerer Offerten, nur zum Lesen. Offerten ohne Summen fehlen.</summary>
    Task<IReadOnlyList<OfferTotals>> ListAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct);
}
