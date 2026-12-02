namespace Helios.Modules.Order.Application.Integration.Rental;

/// <summary>
/// Lesezugriff der Angebote an das Mietkonto (Entwurf Mietkonto VM-1 bis VM-3). Liest auch gelöschte
/// Aufträge, Etappen und Positionen: Das Mietkonto zeigt seine Positionen weiter an, wenn der Auftrag
/// dazu gelöscht wurde, und ein Verkauf oder Transfer muss eine schon gelöschte Zeile erkennen.
/// </summary>
/// <remarks>
/// Umsetzung: <c>…Order.Infrastructure/Persistence/Rental/OrderRentalStore.cs</c>, eingetragen mit
/// <c>services.AddOrderRental();</c>. Jede Abfrage beginnt bei höchstens 200 Ids über den
/// Primärschlüssel; ohne die Filter des Modells schränkt sie den Mandanten selbst ein.
/// </remarks>
public interface IOrderRentalStore
{
    /// <summary>Etappen mit den Angaben ihres Auftrags, auch gelöschte; unbekannte Ids fehlen.</summary>
    /// <param name="taskIds">Die Etappen (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<RentalTaskReferenceDto>> ListTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default);

    /// <summary>Positionen, auch gelöschte; unbekannte Ids fehlen.</summary>
    /// <param name="positionIds">Die Positionen (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<RentalPositionRow>> ListPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default);
}

/// <summary>Eine Position, wie sie die Angebote an das Mietkonto brauchen.</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="TaskId">Ihre Etappe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="TotalAmount">Betrag in Hauswährung.</param>
/// <param name="Status">Status der Position.</param>
/// <param name="IsDeleted">Die Position ist gelöscht.</param>
public sealed record RentalPositionRow(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    Guid ItemId,
    decimal UnitPrice,
    decimal TotalAmount,
    int Status,
    bool IsDeleted);
