namespace Helios.Modules.Warehouse.Application.Wms.Common;

/// <summary>
/// Haken beim Freigeben oder Abschliessen einer Richtung einer Etappe (WR-51; Entwurf «WMS-Kern» 6.3): Teil 3 verwirft
/// die Scanliste der Etappe und Richtung. Speichert nicht.
/// </summary>
public interface IWmsTaskReleaseHook
{
    /// <summary>Die Richtung (1 Auslagern, 2 Einlagern) der Etappe wurde freigegeben oder abgeschlossen.</summary>
    Task OnReleasedAsync(Guid taskId, int direction, CancellationToken cancellationToken);
}

/// <summary>Vorgabe ohne Teil 3: tut nichts.</summary>
public sealed class NoWmsTaskReleaseHook : IWmsTaskReleaseHook
{
    /// <inheritdoc />
    public Task OnReleasedAsync(Guid taskId, int direction, CancellationToken cancellationToken) => Task.CompletedTask;
}
