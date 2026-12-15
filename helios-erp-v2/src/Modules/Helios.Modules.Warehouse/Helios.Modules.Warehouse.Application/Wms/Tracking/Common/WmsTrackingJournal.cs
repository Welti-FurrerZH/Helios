using Helios.Modules.Warehouse.Domain.Wms.Tracking;

namespace Helios.Modules.Warehouse.Application.Wms.Tracking.Common;

/// <summary>Ein gebuchtes Stück für die Grundstufe (Entwurf «WMS-Tracking» 6.3).</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="PositionId">Die Kundenartikel-Position; leer, wenn nicht zuzuordnen.</param>
/// <param name="ClientId">Der Lagerkunde des Auftrags.</param>
/// <param name="ItemId">Der Kundenartikel.</param>
/// <param name="SerialNumberId">Die Seriennummer; leer bei Mengenartikeln.</param>
/// <param name="Direction">Einlagern auf Auftrag = <see cref="TrackingDirection.Inbound"/> (20), Auslagern auf Auftrag = <see cref="TrackingDirection.Outbound"/> (30).</param>
/// <param name="Quantity">Die gebuchte Menge (Seriennummer 1).</param>
/// <param name="RecordedAt">Zeitpunkt der Buchung (Serverzeit).</param>
/// <param name="UserId">Wer bucht.</param>
/// <param name="UserName">Sein Name.</param>
public sealed record WmsBaseStageInput(
    Guid OrderId,
    Guid TaskId,
    Guid? PositionId,
    Guid ClientId,
    Guid ItemId,
    Guid? SerialNumberId,
    TrackingDirection Direction,
    decimal Quantity,
    DateTimeOffset RecordedAt,
    Guid? UserId,
    string UserName);

/// <summary>
/// Modulinterner Vertrag (Entwurf «WMS-Tracking» 6.3; Gesamtplan 3.3): Grundstufen aus der Lagerbuchung auf Auftrag.
/// Benutzer: Buchungsdienst von Teil 1 (WR-53, WR-54). Ändert verfolgte Entitäten und speichert NICHT; gespeichert wird
/// einmal mit der Buchung.
/// </summary>
public interface IWmsTrackingJournal
{
    /// <summary>
    /// WR-T52, WR-T62, WR-T68: je Stück ein Eintrag der Grundstufe (Einlagerung 20, Auslagerung 30), Quelle «Buchung».
    /// Ein schon vorhandener, nicht zurückgenommener Eintrag desselben Stücks (Etappe, Stufe, Artikel, Seriennummer) wird
    /// übergangen; mehrere Eingaben desselben Mengenartikels auf derselben Etappe (z. B. aus zwei Fächern) ergeben einen
    /// Eintrag mit der Summe. Lehnt nichts ab: unvollständige Eingaben werden mit einer Warnung im Protokoll übergangen,
    /// die Buchung bricht seinetwegen nie ab (Entwurf 5.4).
    /// </summary>
    /// <param name="inputs">Die gebuchten Stücke.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Die Anzahl neuer Einträge.</returns>
    Task<int> RecordBaseStagesAsync(IReadOnlyList<WmsBaseStageInput> inputs, CancellationToken cancellationToken);

    /// <summary>
    /// Nur falls Teil 1 eine Stornobuchung baut: die Grundstufen der Stücke einer Etappe und Richtung zurücknehmen (ohne
    /// Speichern). Seriennummern über <paramref name="serialNumberIds"/>, Mengenartikel über <paramref name="itemIds"/>.
    /// </summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="itemIds">Mengenartikel, deren Grundstufe zurückgenommen wird.</param>
    /// <param name="serialNumberIds">Seriennummern, deren Grundstufe zurückgenommen wird.</param>
    /// <param name="userId">Wer storniert.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Die Anzahl zurückgenommener Einträge.</returns>
    Task<int> CancelBaseStagesAsync(
        Guid taskId,
        TrackingDirection direction,
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> serialNumberIds,
        Guid? userId,
        CancellationToken cancellationToken);
}
