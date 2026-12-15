namespace Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;

/// <summary>Ein Wert des Typs 1675 der Stammdaten (Entwurf «WMS-Tracking» 3.4, 6.1).</summary>
/// <param name="Stage">Nummer des Werts = Stufe (nur 20..39 sind Stufen).</param>
/// <param name="Name">Text in der verlangten Sprache (sonst Deutsch).</param>
/// <param name="IsDeleted">Gelöscht: beschriftet alte Einträge, ist nicht mehr wählbar (WR-T57, WR-T73).</param>
public sealed record WmsTrackingStageText(int Stage, string Name, bool IsDeleted);

/// <summary>
/// Port zu den Stammdaten (Entwurf «WMS-Tracking» 6.1): Texte der Stufen. Adapter:
/// <c>Integration/Warehouse/Wms/Tracking/WmsTrackingStageTextsAdapter.cs</c> (<c>ListTypeValues</c> der Systemverwaltung).
/// </summary>
public interface IWmsTrackingStageTexts
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Alle Werte des Typs 1675 (auch gelöschte) in der Sprache; Deutsch, wenn kein Text in der Sprache vorliegt.</summary>
    /// <param name="language">Sprachcode (<c>de</c>, <c>fr</c>, …).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WmsTrackingStageText>> ListAsync(string language, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: leer. Folge: Die Regeln zeigen alle Nummern als «Stufe n» und lassen alle Stufen des Bereichs zu
/// (WR-T57).
/// </summary>
public sealed class UnavailableWmsTrackingStageTexts : IWmsTrackingStageTexts
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<WmsTrackingStageText>> ListAsync(string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTrackingStageText>>([]);
}
