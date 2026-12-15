using Helios.Modules.Warehouse.Domain.Wms.Tracking;

namespace Helios.Modules.Warehouse.Application.Wms.Tracking.Common;

/// <summary>Letzte Stufe einer Seriennummer (WR-T74).</summary>
/// <param name="SerialNumberId">Die Seriennummer.</param>
/// <param name="OrderId">Auftrag des Eintrags.</param>
/// <param name="TaskId">Etappe des Eintrags.</param>
/// <param name="Stage">Die Stufe.</param>
/// <param name="StageName">Beschriftung «Nummer Text» bzw. «Stufe n» (WR-T73).</param>
/// <param name="RecordedAt">Zeitpunkt.</param>
public sealed record WmsSerialTrackingState(Guid SerialNumberId, Guid OrderId, Guid TaskId, int Stage, string StageName, DateTimeOffset RecordedAt);

/// <summary>Stand einer Etappe und Richtung.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Direction">Die Richtung.</param>
/// <param name="CurrentStage">Aktuelle Stufe (WR-T54).</param>
/// <param name="PiecesTracked">Menge auf der aktuellen Stufe (Summe der nicht zurückgenommenen Einträge; «12 von 15 Stück»).</param>
public sealed record WmsTaskTrackingSummary(Guid TaskId, TrackingDirection Direction, int? CurrentStage, decimal PiecesTracked);

/// <summary>
/// Modulinterner Vertrag (Entwurf «WMS-Tracking» 6.3): Lesen des Trackings für Teil 1 und 3 (Einlagerungsliste) und
/// Teil 2 (Kundenartikel). Nur lesend; zurückgenommene Einträge zählen nicht.
/// </summary>
public interface IWmsTrackingReader
{
    /// <summary>Ob auf der Etappe Stufen 21..29 der Einlagerung vorliegen (Soll der Einlagerung am Gerät, 2.7).</summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<bool> HasInboundTrackingAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>
    /// WR-T74: je Seriennummer der jüngste nicht zurückgenommene Eintrag; Seriennummern ohne Eintrag fehlen in der Liste.
    /// </summary>
    /// <param name="serialNumberIds">Die Seriennummern.</param>
    /// <param name="language">Sprache der Beschriftung (<c>de</c>, <c>fr</c>, …).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WmsSerialTrackingState>> GetLastStagesAsync(
        IReadOnlyCollection<Guid> serialNumberIds,
        string language,
        CancellationToken cancellationToken);

    /// <summary>
    /// Je Etappe und Richtung mit mindestens einem nicht zurückgenommenen Eintrag: aktuelle Stufe und Menge darauf;
    /// Etappen und Richtungen ohne Eintrag fehlen in der Liste.
    /// </summary>
    /// <param name="taskIds">Die Etappen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WmsTaskTrackingSummary>> SummarizeAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
}
