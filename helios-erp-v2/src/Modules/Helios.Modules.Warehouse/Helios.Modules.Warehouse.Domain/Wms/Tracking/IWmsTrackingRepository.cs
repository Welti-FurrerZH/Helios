namespace Helios.Modules.Warehouse.Domain.Wms.Tracking;

/// <summary>
/// Datenzugriff auf die Einträge des Trackings (Entwurf «WMS-Tracking» 8.2). Nur anhängen; geändert wird ein Eintrag nur
/// durch das Zurücknehmen (verfolgte Entität). Gespeichert wird einmal am Ende des Befehls.
/// </summary>
public interface IWmsTrackingRepository
{
    /// <summary>
    /// Die Einträge einer Etappe (beide Richtungen), nach Zeitpunkt; höchstens
    /// <see cref="WmsTrackingLimits.MaxEntriesPerQuery"/>. Neue, noch nicht gespeicherte Einträge sind dabei.
    /// </summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="includeCancelled">Auch zurückgenommene.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WmsTrackingEntry>> ListByTaskAsync(Guid taskId, bool includeCancelled, CancellationToken cancellationToken);

    /// <summary>Die Einträge einer Erfassung (Vorgangsschlüssel, WR-T67); höchstens <see cref="WmsTrackingLimits.MaxEntriesPerQuery"/>.</summary>
    /// <param name="operationId">Der Vorgangsschlüssel.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WmsTrackingEntry>> ListByOperationAsync(Guid operationId, CancellationToken cancellationToken);

    /// <summary>Ein Eintrag (verfolgt) oder <c>null</c>.</summary>
    /// <param name="id">Die Id.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<WmsTrackingEntry?> GetAsync(WmsTrackingEntryId id, CancellationToken cancellationToken);

    /// <summary>Hängt einen neuen Eintrag an (ohne Speichern).</summary>
    /// <param name="entry">Der Eintrag.</param>
    void Add(WmsTrackingEntry entry);
}
