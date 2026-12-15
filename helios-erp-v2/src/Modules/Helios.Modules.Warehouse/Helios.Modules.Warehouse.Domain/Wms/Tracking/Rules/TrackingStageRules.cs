using System.Globalization;

namespace Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;

/// <summary>
/// Stufen des Trackings (Entwurf «WMS-Tracking» 4.1, 4.8; WR-T51 bis WR-T57, WR-T69, WR-T73). Reine Funktionen.
/// </summary>
/// <remarks>
/// Berichtigt gegenüber dem Original (<c>usp_WMS_ORDE_GetOrderDetailList.sql</c>): die aktuelle Stufe gilt je Etappe und
/// Richtung statt je Auftrag (TF-01; die Aufrufer geben nur die Stufen einer Etappe und Richtung, siehe
/// <see cref="RecordedStages"/>), die Einlagerung beginnt bei 29 statt 28 (TF-02), und die Grundstufen 20 und 30 sind am
/// Gerät nie wählbar (TF-03). Neu: die aktuelle Stufe bleibt wählbar (Nachtrag vergessener Stücke, A-TR-05).
/// </remarks>
public static class TrackingStageRules
{
    /// <summary>WR-T51: Einlagerung 20..29, Auslagerung 30..39.</summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="stage">Die Stufe.</param>
    public static bool IsInRange(TrackingDirection direction, int stage) => direction switch
    {
        TrackingDirection.Inbound => stage is >= WmsTrackingKeys.InboundBase and <= WmsTrackingKeys.InboundFirst,
        TrackingDirection.Outbound => stage is >= WmsTrackingKeys.OutboundBase and <= WmsTrackingKeys.OutboundLast,
        _ => false,
    };

    /// <summary>WR-T52: Grundstufe der Richtung (20 bzw. 30).</summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="stage">Die Stufe.</param>
    public static bool IsBaseStage(TrackingDirection direction, int stage) => direction switch
    {
        TrackingDirection.Inbound => stage == WmsTrackingKeys.InboundBase,
        TrackingDirection.Outbound => stage == WmsTrackingKeys.OutboundBase,
        _ => false,
    };

    /// <summary>Die Richtung einer Stufe; ausserhalb von 20..39 keine.</summary>
    /// <param name="stage">Die Stufe.</param>
    public static TrackingDirection? DirectionOf(int stage) => stage switch
    {
        >= WmsTrackingKeys.InboundBase and <= WmsTrackingKeys.InboundFirst => TrackingDirection.Inbound,
        >= WmsTrackingKeys.OutboundBase and <= WmsTrackingKeys.OutboundLast => TrackingDirection.Outbound,
        _ => null,
    };

    /// <summary>
    /// Die Stufen der nicht zurückgenommenen Einträge einer Etappe und Richtung (Eingabe für die übrigen Regeln; TF-01:
    /// Einträge anderer Etappen desselben Auftrags zählen nicht; WR-T69: zurückgenommene zählen nicht).
    /// </summary>
    /// <param name="entries">Einträge, auch anderer Etappen oder Richtungen.</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="direction">Die Richtung.</param>
    public static IReadOnlyCollection<int> RecordedStages(IEnumerable<WmsTrackingEntry> entries, Guid taskId, TrackingDirection direction)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries
            .Where(entry => entry.TaskId == taskId && entry.Direction == direction && !entry.IsCancelled)
            .Select(entry => entry.Stage)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// WR-T54: aktuelle Stufe einer Etappe und Richtung – Auslagerung die höchste, Einlagerung die tiefste der erfassten
    /// Stufen der Richtung; ohne Eintrag keine.
    /// </summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="recordedStages">Stufen der nicht zurückgenommenen Einträge der Etappe und Richtung.</param>
    public static int? CurrentStage(TrackingDirection direction, IReadOnlyCollection<int> recordedStages)
    {
        ArgumentNullException.ThrowIfNull(recordedStages);
        var stages = recordedStages.Where(stage => IsInRange(direction, stage)).ToList();
        if (stages.Count == 0)
        {
            return null;
        }

        return direction == TrackingDirection.Outbound ? stages.Max() : stages.Min();
    }

    /// <summary>
    /// WR-T55 bis WR-T57: wählbare Stufen in der Reihenfolge der Anzeige. Auslagerung: die aktuelle und alle höheren bis 39
    /// ohne 30, ohne Eintrag ab 31, aufsteigend. Einlagerung: die aktuelle und alle tieferen bis 21, ohne Eintrag ab 29,
    /// liegt 20 vor keine, absteigend. Mit <paramref name="definedStages"/> nur Stufen mit nicht gelöschtem Text.
    /// </summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="recordedStages">Stufen der nicht zurückgenommenen Einträge der Etappe und Richtung.</param>
    /// <param name="definedStages">Nummern der nicht gelöschten Werte des Typs 1675; <c>null</c> = ohne Texte (alle).</param>
    public static IReadOnlyList<int> SelectableStages(
        TrackingDirection direction,
        IReadOnlyCollection<int> recordedStages,
        IReadOnlyCollection<int>? definedStages)
    {
        var current = CurrentStage(direction, recordedStages);
        IEnumerable<int> candidates;
        switch (direction)
        {
            case TrackingDirection.Outbound:
            {
                var first = Math.Max(current ?? WmsTrackingKeys.OutboundBase + 1, WmsTrackingKeys.OutboundBase + 1);
                candidates = Enumerable.Range(first, WmsTrackingKeys.OutboundLast - first + 1);
                break;
            }

            case TrackingDirection.Inbound:
            {
                if (current == WmsTrackingKeys.InboundBase)
                {
                    return [];
                }

                var first = Math.Min(current ?? WmsTrackingKeys.InboundFirst, WmsTrackingKeys.InboundFirst);
                candidates = Enumerable.Range(WmsTrackingKeys.InboundBase + 1, first - WmsTrackingKeys.InboundBase).Reverse();
                break;
            }

            default:
                return [];
        }

        if (definedStages is not null)
        {
            var defined = definedStages.ToHashSet();
            candidates = candidates.Where(defined.Contains);
        }

        return candidates.ToList();
    }

    /// <summary>
    /// WR-T55, WR-T56: Vorgabe – ohne Eintrag die erste wählbare Stufe (31 bzw. 29), sonst die nächste wählbare über
    /// (Auslagerung) bzw. unter (Einlagerung) der aktuellen; gibt es keine, keine Vorgabe.
    /// </summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="recordedStages">Stufen der nicht zurückgenommenen Einträge der Etappe und Richtung.</param>
    /// <param name="definedStages">Nummern der nicht gelöschten Werte des Typs 1675; <c>null</c> = ohne Texte (alle).</param>
    public static int? DefaultStage(
        TrackingDirection direction,
        IReadOnlyCollection<int> recordedStages,
        IReadOnlyCollection<int>? definedStages)
    {
        var selectable = SelectableStages(direction, recordedStages, definedStages);
        var current = CurrentStage(direction, recordedStages);
        if (current is null)
        {
            return selectable.Count > 0 ? selectable[0] : null;
        }

        foreach (var stage in selectable)
        {
            if (direction == TrackingDirection.Outbound ? stage > current : stage < current)
            {
                return stage;
            }
        }

        return null;
    }

    /// <summary>
    /// WR-T69: Ein Eintrag lässt sich zurücknehmen, wenn er nicht zurückgenommen ist, keine Grundstufe trägt, nicht aus der
    /// Buchung stammt und auf der aktuellen Stufe seiner Etappe und Richtung liegt.
    /// </summary>
    /// <param name="entry">Der Eintrag.</param>
    /// <param name="recordedStages">Stufen der nicht zurückgenommenen Einträge der Etappe und Richtung des Eintrags.</param>
    public static WmsTrackingResult CheckCancellation(WmsTrackingEntry entry, IReadOnlyCollection<int> recordedStages)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var own = entry.CheckCancellable();
        if (own.IsFailed)
        {
            return own;
        }

        return CurrentStage(entry.Direction, recordedStages) == entry.Stage
            ? WmsTrackingResult.Ok()
            : WmsTrackingResult.Fail(
                WmsTrackingRuleNames.NotCurrentStage,
                "Nur Einträge der aktuellen Stufe lassen sich zurücknehmen.");
    }

    /// <summary>WR-T73: Beschriftung «Nummer Text»; ohne Text «Stufe n».</summary>
    /// <param name="stage">Die Stufe.</param>
    /// <param name="text">Der Text des Werts im Typ 1675 (auch eines gelöschten); leer = keiner.</param>
    public static string Label(int stage, string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed)
            ? string.Create(CultureInfo.InvariantCulture, $"Stufe {stage}")
            : string.Create(CultureInfo.InvariantCulture, $"{stage} {trimmed}");
    }
}
