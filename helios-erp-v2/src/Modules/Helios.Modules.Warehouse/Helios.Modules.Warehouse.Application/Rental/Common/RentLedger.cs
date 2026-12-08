using FluentResults;

namespace Helios.Modules.Warehouse.Application.Rental.Common;

/// <summary>
/// Eine Lagerbewegung für das Mietkonto (Gesamtplan 3.3; ersetzt LE <c>RentLedgerEntry</c> und ME
/// <c>RentMovementInput</c>).
/// </summary>
/// <param name="MovementId">Id der Lagerbewegung (R-04); Pflicht, leer: abgelehnt (movement_missing).</param>
/// <param name="IsReturn">Rücknahme statt Lieferung.</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe; Pflicht bei der Lieferung (R-02).</param>
/// <param name="PositionId">Auftragsposition; Pflicht bei der Lieferung (R-01).</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="Quantity">Menge grösser als 0 (G-W11).</param>
/// <param name="ValueDate">Valuta.</param>
/// <param name="Text">Text der Journalzeile.</param>
public sealed record RentLedgerMovement(
    Guid MovementId,
    bool IsReturn,
    Guid OrderId,
    Guid? TaskId,
    Guid? PositionId,
    Guid ItemId,
    decimal Quantity,
    DateOnly ValueDate,
    string Text);

/// <summary>Ergebnis je Bewegung.</summary>
/// <param name="MovementId">Id der Lagerbewegung.</param>
/// <param name="Applied"><c>false</c> mit <paramref name="Rule"/> <c>null</c>: schon gebucht (R-04).</param>
/// <param name="RentAccountLineIds">Die gebuchten (bzw. schon gebuchten) Positionen.</param>
/// <param name="Rule">Gesetzt: abgelehnt (warehouse.rent.ledger.*, warehouse.rent.quantity_invalid, warehouse.rent.reference_mismatch); der Rest einer Rücknahme (R-03) und eine Lieferung auf eine geschlossene Position (R-05) lehnen nicht ab.</param>
/// <param name="BilledThrough">
/// Nur bei einer gebuchten Bewegung, deren Valuta vor «fakturiert bis» (R-31) einer gebuchten Position liegt:
/// dieses Datum (das späteste der betroffenen Positionen). Die Lagerbuchung zeigt damit einen Hinweis; abgelehnt
/// wird nicht (Vorausfakturierung, C-093). Sonst <c>null</c>.
/// </param>
public sealed record RentLedgerOutcome(
    Guid MovementId,
    bool Applied,
    IReadOnlyList<Guid> RentAccountLineIds,
    string? Rule,
    DateOnly? BilledThrough = null);

/// <summary>Offene Mietmenge einer Position (LE R-L31, ME R-03).</summary>
public sealed record OpenRentQuantity(Guid OrderId, Guid TaskId, Guid? PositionId, Guid ItemId, Guid RentAccountLineId, decimal Balance);

/// <summary>
/// Modulinterner Vertrag zwischen Lagerbuchung und Mietkonto (Gesamtplan 3.3, G-W02). Vertrag: Paket MK;
/// Umsetzung: Paket MA (<c>Rental/Integration/RentLedger.cs</c>), eingetragen in <c>AddRentalOffers()</c>.
/// </summary>
public interface IRentLedger
{
    /// <summary>Offene Mietmengen eines Auftrags: nicht geschlossene Positionen der Art 1 mit Saldo &gt; 0.</summary>
    Task<IReadOnlyList<OpenRentQuantity>> ListOpenAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Bucht die Bewegungen (ME R-01 bis R-05) in die verfolgten Konten und Positionen und speichert NICHT: der
    /// Befehl des Aufrufers speichert alles einmal. Scheitert nur, wenn der Auftrag nicht erreichbar ist.
    /// </summary>
    Task<Result<IReadOnlyList<RentLedgerOutcome>>> RecordAsync(IReadOnlyList<RentLedgerMovement> movements, CancellationToken cancellationToken);
}
