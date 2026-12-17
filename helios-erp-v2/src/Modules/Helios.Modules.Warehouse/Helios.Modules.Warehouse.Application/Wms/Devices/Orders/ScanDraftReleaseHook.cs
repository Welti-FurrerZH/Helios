using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

/// <summary>
/// Umsetzung von <see cref="IWmsTaskReleaseHook"/> (Entwurf «Scanner-App» 6.1, Abgleich 26.11.2026; Kern 6.6): Teil 1
/// ruft den Haken, wenn die Sperre einer Etappe von aussen endet (Abbrechen, Lagerauftrag abschliessen, Freigabe durch
/// die Lagerleitung, gelungene Handbuchung «aus Auftrag»). Die Scanliste derselben Etappe und Richtung wird verworfen;
/// gespeichert wird im Befehl des Aufrufers.
/// </summary>
internal sealed class ScanDraftReleaseHook(IScanDraftRepository drafts) : IWmsTaskReleaseHook
{
    /// <inheritdoc />
    public async Task OnReleasedAsync(Guid taskId, int direction, CancellationToken cancellationToken)
    {
        if (taskId == Guid.Empty || !Enum.IsDefined((WmsDirection)direction))
        {
            return;
        }

        var function = ScanFunctionTexts.FunctionOf((WmsDirection)direction);
        var draft = await drafts.FindForTaskAsync(taskId, function, cancellationToken).ConfigureAwait(false);
        if (draft is not null)
        {
            drafts.Remove(draft);
        }
    }
}
