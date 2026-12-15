using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Tracking.Common;

/// <summary>
/// Fehler des Trackings (Regelnamen <c>wms.tracking.*</c>, <see cref="WmsTrackingRuleNames"/>; Entwurf «WMS-Tracking» 8.2).
/// Wie im Lager: <see cref="BusinessRuleError"/> mit dem Regelnamen als Metadatum <c>rule</c>.
/// </summary>
public static class WmsTrackingErrors
{
    /// <summary>Kurzname des Ports der Stufentexte (<c>IntegrationErrors.Unavailable</c>).</summary>
    public const string StageTextsPort = "wms_tracking_stage_texts";

    /// <summary>WR-T58: Etappe nicht gefunden, gelöscht oder nicht eindeutig.</summary>
    public static BusinessRuleError TaskNotFound() =>
        Rule(WmsTrackingRuleNames.TaskNotFound, "Etappe nicht gefunden. Bitte Strichcode oder Auftrags- und Etappennummer prüfen.");

    /// <summary>WR-T58: Der Auftrag ist kein Lagerauftrag.</summary>
    public static BusinessRuleError NotAStorageOrder() =>
        Rule(WmsTrackingRuleNames.NotAStorageOrder, "Der Auftrag ist kein Lagerauftrag (kein Lagerkunde).");

    /// <summary>Der Eintrag fehlt.</summary>
    /// <param name="id">Die Id.</param>
    public static NotFoundError EntryNotFound(Guid id) => new("Tracking-Eintrag", id);

    /// <summary>WR-T69: nicht auf der aktuellen Stufe.</summary>
    public static BusinessRuleError NotCurrentStage() =>
        Rule(WmsTrackingRuleNames.NotCurrentStage, "Nur Einträge der aktuellen Stufe lassen sich zurücknehmen.");

    /// <summary>Eine Ablehnung der Domäne als Fehler der Anwendung.</summary>
    /// <param name="result">Die Ablehnung.</param>
    /// <exception cref="ArgumentException">Das Ergebnis ist ein Erfolg.</exception>
    public static BusinessRuleError From(WmsTrackingResult result)
    {
        if (result.IsSuccess)
        {
            throw new ArgumentException("Ein Erfolg ist kein Fehler.", nameof(result));
        }

        return Rule(result.Rule, result.Message);
    }

    /// <summary>Eine Ablehnung der Domäne mit Wert als Fehler der Anwendung.</summary>
    /// <param name="result">Die Ablehnung.</param>
    /// <typeparam name="T">Typ des Werts.</typeparam>
    public static BusinessRuleError From<T>(WmsTrackingResult<T> result) => From(result.WithoutValue());

    /// <summary>Fehler mit Regelname.</summary>
    /// <param name="rule">Regelname.</param>
    /// <param name="message">Meldung.</param>
    public static BusinessRuleError Rule(string rule, string message) => WarehouseErrors.Rule(rule, message);
}
