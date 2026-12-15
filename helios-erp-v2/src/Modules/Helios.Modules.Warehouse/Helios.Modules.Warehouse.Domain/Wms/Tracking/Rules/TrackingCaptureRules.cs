namespace Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;

/// <summary>Ergebnis einer Zeile der Erfassung (WR-T66: nichts wird still verworfen, Berichtigung TF-09).</summary>
public enum TrackingCaptureOutcome
{
    /// <summary>Erfasst (bzw. beim Prüfen: würde erfasst).</summary>
    Saved = 0,

    /// <summary>Auf dieser Stufe schon erfasst (WR-T62); kein Fehler.</summary>
    AlreadyRecorded = 1,

    /// <summary>Rückfrage: Fremdartikel bzw. nicht auf diesem Auftrag ausgelagert (WR-T60).</summary>
    NeedsConfirmation = 2,

    /// <summary>Abgelehnt mit Grund.</summary>
    Rejected = 3,
}

/// <summary>Die Erfassung, zu der eine Zeile gehört.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="ClientId">Der Lagerkunde des Auftrags.</param>
/// <param name="Direction">Die Richtung.</param>
/// <param name="ConfirmForeign">Rückfragen sind bestätigt («Trotzdem erfassen»).</param>
public sealed record TrackingCaptureContext(Guid TaskId, Guid ClientId, TrackingDirection Direction, bool ConfirmForeign);

/// <summary>
/// Vorgeladene Angaben einer Zeile (Seriennummer oder Mengenartikel). Die Anwendung lädt sie gesammelt (Teil 1:
/// Seriennummern, Kundenartikel, Positionen der Richtung; Teil 5: Einträge der Etappe) und ruft dann
/// <see cref="TrackingCaptureRules.Evaluate"/>.
/// </summary>
/// <param name="Key">Anzeige der Zeile: Seriennummer bzw. Artikel-Nr.</param>
/// <param name="IsSerialLine">Zeile über eine Seriennummer (sonst über eine Menge).</param>
/// <param name="SerialNumberId">Die gefundene, nicht gelöschte Seriennummer; leer = unbekannt (bzw. Mengenartikel).</param>
/// <param name="ItemId">Der Kundenartikel; leer = unbekannt oder gelöscht.</param>
/// <param name="ItemClientId">Der Lagerkunde des Kundenartikels; leer = ohne.</param>
/// <param name="ItemHasSerialNumbers">Der Kundenartikel führt Seriennummern.</param>
/// <param name="Quantity">Die Menge (Seriennummer 1).</param>
/// <param name="IsInStock">Die Seriennummer ist an Lager (Zustand 1 oder 2 von Teil 1).</param>
/// <param name="IsIssuedOnTask">Die Seriennummer ist auf dieser Etappe ausgelagert (Grundstufe 30 bzw. letzte Auslagerung).</param>
/// <param name="HasPositionOfDirection">Die Etappe hat eine Position dieses Artikels in der Richtung.</param>
/// <param name="IsAlreadyRecorded">Auf dieser Etappe und Stufe liegt schon ein nicht zurückgenommener Eintrag des Stücks.</param>
public sealed record TrackingCaptureCandidate(
    string Key,
    bool IsSerialLine,
    Guid? SerialNumberId,
    Guid? ItemId,
    Guid? ItemClientId,
    bool ItemHasSerialNumbers,
    decimal Quantity,
    bool IsInStock,
    bool IsIssuedOnTask,
    bool HasPositionOfDirection,
    bool IsAlreadyRecorded);

/// <summary>Ergebnis einer Zeile.</summary>
/// <param name="Outcome">Das Ergebnis.</param>
/// <param name="Rule">Regelname (<see cref="WmsTrackingRuleNames"/>); leer bei «erfasst».</param>
/// <param name="Message">Meldung für die Anzeige.</param>
/// <param name="IsForeign">Erfasst ohne Position der Richtung: Teil 1 legt die Fremdartikel-Position an (WR-T63).</param>
public sealed record TrackingCaptureVerdict(TrackingCaptureOutcome Outcome, string? Rule, string Message, bool IsForeign = false)
{
    /// <summary>Die Zeile wird erfasst.</summary>
    public bool IsSaved => Outcome == TrackingCaptureOutcome.Saved;
}

/// <summary>Eine erfasste Menge eines Artikels (für <see cref="TrackingCaptureRules.ForeignItemDeliveredQuantity"/>).</summary>
/// <param name="SerialNumberId">Die Seriennummer; leer bei Mengenartikeln.</param>
/// <param name="Quantity">Die Menge.</param>
public sealed record TrackedQuantity(Guid? SerialNumberId, decimal Quantity);

/// <summary>
/// Reine Prüfung der Erfassung je Zeile über vorgeladene Angaben (Entwurf «WMS-Tracking» 4.2, 4.8; WR-T59 bis WR-T64,
/// WR-T66). Die Prüfung beim Scannen und beim Speichern ist dieselbe (WR-T61, Berichtigung TF-07).
/// </summary>
public static class TrackingCaptureRules
{
    /// <summary>
    /// WR-T51, WR-T52, WR-T55 bis WR-T57: Die gewählte Stufe liegt im Bereich der Richtung, ist keine Grundstufe und ist
    /// wählbar. Gilt für die ganze Erfassung, nicht je Zeile.
    /// </summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="stage">Die gewählte Stufe.</param>
    /// <param name="recordedStages">Stufen der nicht zurückgenommenen Einträge der Etappe und Richtung.</param>
    /// <param name="definedStages">Nummern der nicht gelöschten Werte des Typs 1675; <c>null</c> = ohne Texte (alle).</param>
    public static WmsTrackingResult CheckStage(
        TrackingDirection direction,
        int stage,
        IReadOnlyCollection<int> recordedStages,
        IReadOnlyCollection<int>? definedStages)
    {
        var check = WmsTrackingEntry.CheckCaptureStage(direction, stage);
        if (check.IsFailed)
        {
            return check;
        }

        return TrackingStageRules.SelectableStages(direction, recordedStages, definedStages).Contains(stage)
            ? WmsTrackingResult.Ok()
            : WmsTrackingResult.Fail(
                WmsTrackingRuleNames.StageNotSelectable,
                "Diese Stufe ist für die Etappe nicht wählbar. Bitte das Blatt neu laden.");
    }

    /// <summary>WR-T59, WR-T60, WR-T62, WR-T64: Ergebnis einer Zeile.</summary>
    /// <param name="context">Die Erfassung.</param>
    /// <param name="candidate">Die Zeile.</param>
    public static TrackingCaptureVerdict Evaluate(TrackingCaptureContext context, TrackingCaptureCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(candidate);

        var identity = CheckIdentity(context, candidate);
        if (identity is not null)
        {
            return identity;
        }

        var quantity = WmsTrackingEntry.CheckQuantity(candidate.IsSerialLine ? candidate.SerialNumberId : null, candidate.Quantity);
        if (quantity.IsFailed)
        {
            return Rejected(quantity.Rule, quantity.Message);
        }

        if (candidate.IsAlreadyRecorded)
        {
            return new TrackingCaptureVerdict(TrackingCaptureOutcome.AlreadyRecorded, WmsTrackingRuleNames.AlreadyRecorded, "Auf dieser Stufe schon erfasst.");
        }

        return CheckAgainstTask(context, candidate);
    }

    /// <summary>
    /// <see cref="Evaluate"/> für alle Zeilen einer Erfassung in ihrer Reihenfolge; dasselbe Stück ein zweites Mal
    /// (gleiche Seriennummer bzw. gleicher Mengenartikel) ergibt «schon erfasst» (WR-T62).
    /// </summary>
    /// <param name="context">Die Erfassung.</param>
    /// <param name="candidates">Die Zeilen.</param>
    public static IReadOnlyList<TrackingCaptureVerdict> EvaluateAll(TrackingCaptureContext context, IReadOnlyList<TrackingCaptureCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var seen = new HashSet<(Guid? ItemId, Guid? SerialNumberId)>();
        var verdicts = new List<TrackingCaptureVerdict>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var verdict = Evaluate(context, candidate);
            if (verdict.Outcome is TrackingCaptureOutcome.Saved or TrackingCaptureOutcome.NeedsConfirmation
                && !seen.Add((candidate.ItemId, candidate.IsSerialLine ? candidate.SerialNumberId : null)))
            {
                verdict = new TrackingCaptureVerdict(
                    TrackingCaptureOutcome.AlreadyRecorded,
                    WmsTrackingRuleNames.AlreadyRecorded,
                    "Steht in dieser Erfassung schon einmal.");
            }

            verdicts.Add(verdict);
        }

        return verdicts;
    }

    /// <summary>
    /// WR-T63 (Berichtigung TF-08): «geliefert» einer Fremdartikel-Position = Anzahl verschiedener erfasster Seriennummern
    /// bzw. höchste erfasste Menge des Mengenartikels.
    /// </summary>
    /// <param name="tracked">Die nicht zurückgenommenen Einträge dieses Artikels auf der Etappe und Richtung, auch die neuen.</param>
    public static decimal ForeignItemDeliveredQuantity(IEnumerable<TrackedQuantity> tracked)
    {
        ArgumentNullException.ThrowIfNull(tracked);
        var list = tracked.ToList();
        var serials = list
            .Where(entry => entry.SerialNumberId is { } serial && serial != Guid.Empty)
            .Select(entry => entry.SerialNumberId)
            .Distinct()
            .Count();
        var quantities = list.Where(entry => entry.SerialNumberId is null || entry.SerialNumberId == Guid.Empty).Select(entry => entry.Quantity).ToList();
        return serials + (quantities.Count == 0 ? 0m : Math.Max(0m, quantities.Max()));
    }

    /// <summary>
    /// WR-T63 über Einträge: nimmt die nicht zurückgenommenen Einträge des Artikels auf der Etappe und Richtung.
    /// </summary>
    /// <param name="entries">Einträge der Etappe (auch neue, noch nicht gespeicherte).</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="itemId">Der Artikel.</param>
    public static decimal ForeignItemDeliveredQuantity(IEnumerable<WmsTrackingEntry> entries, Guid taskId, TrackingDirection direction, Guid itemId)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return ForeignItemDeliveredQuantity(entries
            .Where(entry => entry.TaskId == taskId && entry.Direction == direction && entry.ItemId == itemId && !entry.IsCancelled)
            .Select(entry => new TrackedQuantity(entry.SerialNumberId, entry.Quantity)));
    }

    private static TrackingCaptureVerdict? CheckIdentity(TrackingCaptureContext context, TrackingCaptureCandidate candidate)
    {
        if (candidate.IsSerialLine && (candidate.SerialNumberId is null || candidate.SerialNumberId == Guid.Empty || candidate.ItemId is null))
        {
            return Rejected(WmsTrackingRuleNames.SerialUnknown, "Seriennummer unbekannt – über «Hinzufügen» erfassen.");
        }

        if (candidate.ItemId is null || candidate.ItemId == Guid.Empty)
        {
            return Rejected(WmsTrackingRuleNames.ItemUnknown, "Artikel unbekannt.");
        }

        if (candidate.ItemClientId is null || candidate.ItemClientId == Guid.Empty)
        {
            return Rejected(WmsTrackingRuleNames.ItemWithoutClient, "Der Artikel ist keinem Lagerkunden zugeordnet.");
        }

        if (candidate.ItemClientId != context.ClientId)
        {
            return Rejected(
                WmsTrackingRuleNames.SerialWrongClient,
                candidate.IsSerialLine ? "Seriennummer gehört einem anderen Lagerkunden." : "Der Artikel gehört einem anderen Lagerkunden.");
        }

        if (candidate.IsSerialLine && !candidate.ItemHasSerialNumbers)
        {
            return Rejected(WmsTrackingRuleNames.QuantityRequired, "Dieser Artikel führt keine Seriennummern; bitte die Menge erfassen.");
        }

        return !candidate.IsSerialLine && candidate.ItemHasSerialNumbers
            ? Rejected(WmsTrackingRuleNames.SerialRequired, "Dieser Artikel führt Seriennummern; bitte die Seriennummern scannen.")
            : null;
    }

    private static TrackingCaptureVerdict CheckAgainstTask(TrackingCaptureContext context, TrackingCaptureCandidate candidate)
    {
        if (candidate.IsSerialLine && context.Direction == TrackingDirection.Inbound && candidate.IsInStock)
        {
            return Rejected(WmsTrackingRuleNames.SerialInStock, "Die Seriennummer ist bereits an Lager.");
        }

        if (candidate.IsSerialLine && context.Direction == TrackingDirection.Outbound && !candidate.IsIssuedOnTask)
        {
            return context.ConfirmForeign
                ? Saved(isForeign: !candidate.HasPositionOfDirection)
                : new TrackingCaptureVerdict(
                    TrackingCaptureOutcome.NeedsConfirmation,
                    WmsTrackingRuleNames.SerialNotOnTask,
                    "Nicht auf diesem Auftrag ausgelagert – trotzdem erfassen?");
        }

        if (!candidate.HasPositionOfDirection)
        {
            return context.ConfirmForeign
                ? Saved(isForeign: true)
                : new TrackingCaptureVerdict(
                    TrackingCaptureOutcome.NeedsConfirmation,
                    WmsTrackingRuleNames.ForeignItem,
                    "Fremdartikel: keine Position auf dieser Etappe – trotzdem erfassen?");
        }

        return Saved(isForeign: false);
    }

    private static TrackingCaptureVerdict Saved(bool isForeign) =>
        new(TrackingCaptureOutcome.Saved, null, "Erfasst.", isForeign);

    private static TrackingCaptureVerdict Rejected(string rule, string message) =>
        new(TrackingCaptureOutcome.Rejected, rule, message);
}
