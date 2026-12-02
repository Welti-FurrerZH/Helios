using FluentResults;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;

namespace Helios.Modules.Warehouse.Application.Common.Bookings;

/// <summary>Eine Zeile einer Buchung.</summary>
/// <param name="LineNumber">Zeile, ab 1, eindeutig in der Buchung.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="Quantity">Menge &gt; 0.</param>
/// <param name="SourceLocationId">Quelle (Auslagern, Umlagern).</param>
/// <param name="TargetLocationId">Ziel (Einlagern, Umlagern).</param>
/// <param name="Description">Beschreibung (R-L25).</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="PositionId">Auftragsposition.</param>
public sealed record StockBookingLineInput(
    int LineNumber,
    Guid ItemId,
    decimal Quantity,
    Guid? SourceLocationId,
    Guid? TargetLocationId,
    string Description,
    Guid? OrderId,
    Guid? TaskId,
    Guid? PositionId);

/// <summary>Eine Buchung (ein Vorgang; R-L20: alle Zeilen oder keine).</summary>
/// <param name="BookingId">Vorgang; dieselbe Id noch einmal bucht nicht (R-L35).</param>
/// <param name="Mode">Reiter.</param>
/// <param name="ValueDate">Valuta (R-L26).</param>
/// <param name="IsReturn">Rücknahme (R-L34).</param>
/// <param name="Lines">Die Zeilen.</param>
/// <param name="InventoryRunId">Inventurlauf der Korrektur (R-L44).</param>
/// <param name="SkipScopeCheck">Sichtbereich nicht prüfen (Verbuchen einer Inventur: der Lauf ist geprüft).</param>
public sealed record StockBookingRequest(
    Guid BookingId,
    BookingMode Mode,
    DateOnly ValueDate,
    bool IsReturn,
    IReadOnlyList<StockBookingLineInput> Lines,
    Guid? InventoryRunId,
    bool SkipScopeCheck);

/// <summary>Ergebnis einer Buchung ((Gesamtplan) ohne <c>RentPending</c>).</summary>
/// <param name="BookingId">Der Vorgang.</param>
/// <param name="MovementCount">Anzahl Bewegungen.</param>
/// <param name="Issues">Fehler je Zeile; nicht leer = nichts gebucht.</param>
/// <param name="Warnings">Hinweise (z. B. Rest einer Rücknahme ohne Position).</param>
/// <param name="OrderSynced">Die Nachmeldung an den Auftrag ist erledigt (oder nicht nötig).</param>
/// <param name="MovementIds">Die Bewegungen in Zeilenfolge.</param>
public sealed record StockBookingResult(
    Guid BookingId,
    int MovementCount,
    IReadOnlyList<BookingIssue> Issues,
    IReadOnlyList<string> Warnings,
    bool OrderSynced,
    IReadOnlyList<Guid> MovementIds);

/// <summary>
/// Bucht Bestände und Bewegungen in einer Speicherung (Vertrag LK, Umsetzung <c>StockBookingService</c>
/// in Paket LB; benutzt von LB, LN und später dem Scanner).
/// </summary>
public interface IStockBookingService
{
    /// <summary>Bucht die Zeilen (R-L20 bis R-L36).</summary>
    /// <param name="request">Die Buchung.</param>
    /// <param name="origin">Herkunft der Bewegungen.</param>
    /// <param name="userId">Buchender Benutzer.</param>
    /// <param name="ct">Abbruchsignal.</param>
    Task<Result<StockBookingResult>> BookAsync(StockBookingRequest request, StockMovementOrigin origin, Guid? userId, CancellationToken ct);
}
