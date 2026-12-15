using System.Globalization;
using Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Tracking;

/// <summary>Angaben eines neuen Eintrags (Entwurf «WMS-Tracking» 8.2).</summary>
/// <param name="OrderId">Der Auftrag (Modul Auftrag).</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="PositionId">Die Position bzw. Kundenartikel-Position; leer, wenn nicht zuzuordnen.</param>
/// <param name="ClientId">Der Lagerkunde des Auftrags (beim Erfassen festgehalten).</param>
/// <param name="ItemId">Der Kundenartikel (nie leer, Berichtigung TF-04).</param>
/// <param name="SerialNumberId">Die Seriennummer; leer bei Mengenartikeln.</param>
/// <param name="Direction">Die Richtung (WR-T53).</param>
/// <param name="Stage">Die Stufe (WR-T51).</param>
/// <param name="Quantity">Die Menge (WR-T64).</param>
/// <param name="RecordedAt">Zeitpunkt (Serverzeit).</param>
/// <param name="RecordedByUserId">Die erfassende Person (WR-T65).</param>
/// <param name="RecordedByName">Ihr Name (höchstens 200 Zeichen; länger wird gekürzt).</param>
public sealed record WmsTrackingEntryData(
    Guid OrderId,
    Guid TaskId,
    Guid? PositionId,
    Guid ClientId,
    Guid ItemId,
    Guid? SerialNumberId,
    TrackingDirection Direction,
    int Stage,
    decimal Quantity,
    DateTimeOffset RecordedAt,
    Guid? RecordedByUserId,
    string RecordedByName);

/// <summary>
/// Eintrag des Trackings (Tabelle <c>wms_tracking_entries</c>; Altsystem <c>tblItemSerialTrackingJournal</c>; Entwurf
/// «WMS-Tracking» 3.3). Nur anhängen: ein Eintrag ändert sich nur durch das Zurücknehmen (WR-T69), gelöscht wird nie.
/// Muster: Bewegung des Lagers (<c>StockMovement</c>).
/// </summary>
public sealed class WmsTrackingEntry : Entity<WmsTrackingEntryId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    private WmsTrackingEntry(WmsTrackingEntryId id)
        : base(id)
    {
    }

    private WmsTrackingEntry()
    {
    }

    /// <summary>Der Auftrag.</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Die Etappe.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Die Position bzw. Kundenartikel-Position; leer, wenn nicht zuzuordnen.</summary>
    public Guid? PositionId { get; private set; }

    /// <summary>Der Lagerkunde des Auftrags.</summary>
    public Guid ClientId { get; private set; }

    /// <summary>Der Kundenartikel.</summary>
    public Guid ItemId { get; private set; }

    /// <summary>Die Seriennummer; leer bei Mengenartikeln.</summary>
    public Guid? SerialNumberId { get; private set; }

    /// <summary>Die Richtung.</summary>
    public TrackingDirection Direction { get; private set; }

    /// <summary>Die Stufe 20..39.</summary>
    public int Stage { get; private set; }

    /// <summary>Die Menge (Seriennummer 1).</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Die Herkunft.</summary>
    public TrackingSource Source { get; private set; }

    /// <summary>Vorgangsschlüssel der Erfassung am Gerät (WR-T67).</summary>
    public Guid? OperationId { get; private set; }

    /// <summary>Zeitpunkt der Erfassung (Serverzeit).</summary>
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>Die erfassende Person.</summary>
    public Guid? RecordedByUserId { get; private set; }

    /// <summary>Ihr Name zum Zeitpunkt der Erfassung.</summary>
    public string RecordedByName { get; private set; } = string.Empty;

    /// <summary>Zurückgenommen (WR-T69); bleibt sichtbar, zählt nicht.</summary>
    public bool IsCancelled { get; private set; }

    /// <summary>Zeitpunkt des Zurücknehmens.</summary>
    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Wer zurückgenommen hat.</summary>
    public Guid? CancelledByUserId { get; private set; }

    /// <summary>Schlüssel des Altsystems (<c>intItemSerialTrackingJournalID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public string CreatedBy { get; private set; } = string.Empty;

    /// <inheritdoc />
    public DateTimeOffset? ModifiedAt { get; private set; }

    /// <inheritdoc />
    public string? ModifiedBy { get; private set; }

    /// <summary>
    /// WR-T52, WR-T68: Grundstufe 20 (Einlagerung) bzw. 30 (Auslagerung) aus der Buchung auf Auftrag; Quelle «Buchung».
    /// </summary>
    /// <param name="data">Die Angaben; <see cref="WmsTrackingEntryData.Stage"/> ist die Grundstufe der Richtung.</param>
    public static WmsTrackingResult<WmsTrackingEntry> RecordBaseStage(WmsTrackingEntryData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var check = CheckComplete(data);
        if (check.IsSuccess && !TrackingStageRules.IsBaseStage(data.Direction, data.Stage))
        {
            check = WmsTrackingResult.Fail(
                WmsTrackingRuleNames.StageOutOfRange,
                Invariant($"Die Buchung schreibt nur die Grundstufe {WmsTrackingKeys.BaseStage(data.Direction)}, nicht {data.Stage}."));
        }

        if (check.IsSuccess)
        {
            check = CheckQuantity(data.SerialNumberId, data.Quantity);
        }

        return check.IsFailed
            ? WmsTrackingResult<WmsTrackingEntry>.Fail(check.Rule, check.Message)
            : WmsTrackingResult<WmsTrackingEntry>.Ok(Create(data, TrackingSource.Booking, operationId: null, legacyId: null, isCancelled: false));
    }

    /// <summary>
    /// WR-T51, WR-T52, WR-T64: Erfassung am Gerät, Stufen 21..29 bzw. 31..39 (nie die Grundstufe, Berichtigung TF-03);
    /// Quelle «Gerät». Ob die Stufe wählbar ist (WR-T55 bis WR-T57), prüft <see cref="TrackingCaptureRules.CheckStage"/>.
    /// </summary>
    /// <param name="data">Die Angaben.</param>
    /// <param name="operationId">Vorgangsschlüssel der Erfassung (WR-T67).</param>
    public static WmsTrackingResult<WmsTrackingEntry> RecordCapture(WmsTrackingEntryData data, Guid operationId)
    {
        ArgumentNullException.ThrowIfNull(data);
        var check = CheckComplete(data);
        if (check.IsSuccess && operationId == Guid.Empty)
        {
            check = WmsTrackingResult.Fail(WmsTrackingRuleNames.EntryIncomplete, "Eine Erfassung braucht einen Vorgangsschlüssel.");
        }

        if (check.IsSuccess)
        {
            check = CheckCaptureStage(data.Direction, data.Stage);
        }

        if (check.IsSuccess)
        {
            check = CheckQuantity(data.SerialNumberId, data.Quantity);
        }

        return check.IsFailed
            ? WmsTrackingResult<WmsTrackingEntry>.Fail(check.Rule, check.Message)
            : WmsTrackingResult<WmsTrackingEntry>.Ok(Create(data, TrackingSource.Device, operationId, legacyId: null, isCancelled: false));
    }

    /// <summary>
    /// Übernahme aus dem Altsystem: Stufen 20..39, die Richtung passt zur Stufe, Menge grösser als 0 mit höchstens zwei
    /// Nachkommastellen; Quelle «Übernahme». Die Mengenregel der Seriennummern (1) prüft die Übernahme nicht: Abweichungen
    /// des Altjournals nennt ihr Bericht (Paket TRU).
    /// </summary>
    /// <param name="data">Die Angaben.</param>
    /// <param name="legacyId">Schlüssel des Altsystems (grösser als 0).</param>
    /// <param name="isCancelled">Im Altsystem als gelöscht markiert.</param>
    public static WmsTrackingResult<WmsTrackingEntry> Import(WmsTrackingEntryData data, int legacyId, bool isCancelled)
    {
        ArgumentNullException.ThrowIfNull(data);
        var check = CheckComplete(data);
        if (check.IsSuccess && legacyId <= 0)
        {
            check = WmsTrackingResult.Fail(WmsTrackingRuleNames.EntryIncomplete, "Eine Übernahme braucht den Schlüssel des Altsystems.");
        }

        if (check.IsSuccess && TrackingStageRules.DirectionOf(data.Stage) != data.Direction)
        {
            check = OutOfRange(data.Direction, data.Stage);
        }

        if (check.IsSuccess)
        {
            check = CheckQuantity(serialNumberId: null, data.Quantity);
        }

        return check.IsFailed
            ? WmsTrackingResult<WmsTrackingEntry>.Fail(check.Rule, check.Message)
            : WmsTrackingResult<WmsTrackingEntry>.Ok(Create(data, TrackingSource.Import, operationId: null, legacyId, isCancelled));
    }

    /// <summary>
    /// WR-T69: Ob sich dieser Eintrag für sich genommen zurücknehmen lässt (nicht zurückgenommen, keine Grundstufe, nicht
    /// aus der Buchung). Ob er auf der aktuellen Stufe liegt, prüft <see cref="TrackingStageRules.CheckCancellation"/>.
    /// </summary>
    public WmsTrackingResult CheckCancellable()
    {
        if (IsCancelled)
        {
            return WmsTrackingResult.Fail(WmsTrackingRuleNames.AlreadyCancelled, "Der Eintrag ist schon zurückgenommen.");
        }

        return Source == TrackingSource.Booking || TrackingStageRules.IsBaseStage(Direction, Stage)
            ? WmsTrackingResult.Fail(
                WmsTrackingRuleNames.BaseStageNotCancellable,
                "Grundstufen folgen der Lagerbuchung und lassen sich nicht zurücknehmen.")
            : WmsTrackingResult.Ok();
    }

    /// <summary>
    /// WR-T69: Zurücknehmen durch eine Person mit dem Recht <c>.delete</c> (Quelle Gerät oder Übernahme). Der Aufrufer
    /// prüft vorher die aktuelle Stufe (<see cref="TrackingStageRules.CheckCancellation"/>).
    /// </summary>
    /// <param name="userId">Wer zurücknimmt.</param>
    /// <param name="at">Zeitpunkt (Serverzeit).</param>
    public WmsTrackingResult Cancel(Guid userId, DateTimeOffset at)
    {
        var check = CheckCancellable();
        if (check.IsFailed)
        {
            return check;
        }

        MarkCancelled(userId, at);
        return WmsTrackingResult.Ok();
    }

    /// <summary>
    /// Grundstufe zurücknehmen, wenn Teil 1 eine Buchung auf Auftrag storniert (<c>IWmsTrackingJournal.CancelBaseStagesAsync</c>).
    /// </summary>
    /// <param name="userId">Wer storniert; leer = unbekannt.</param>
    /// <param name="at">Zeitpunkt (Serverzeit).</param>
    /// <returns><c>true</c>, wenn der Eintrag jetzt zurückgenommen ist; <c>false</c>, wenn er es schon war.</returns>
    /// <exception cref="InvalidOperationException">Der Eintrag stammt nicht aus der Buchung (Programmfehler).</exception>
    public bool WithdrawBaseStage(Guid? userId, DateTimeOffset at)
    {
        if (Source != TrackingSource.Booking)
        {
            throw new InvalidOperationException("Eine Stornobuchung nimmt nur Grundstufen aus der Lagerbuchung zurück.");
        }

        if (IsCancelled)
        {
            return false;
        }

        MarkCancelled(userId, at);
        return true;
    }

    /// <inheritdoc />
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <inheritdoc />
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <inheritdoc />
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>WR-T64: Seriennummer genau 1; Menge grösser als 0 mit höchstens zwei Nachkommastellen.</summary>
    /// <param name="serialNumberId">Die Seriennummer; leer bei Mengenartikeln.</param>
    /// <param name="quantity">Die Menge.</param>
    public static WmsTrackingResult CheckQuantity(Guid? serialNumberId, decimal quantity)
    {
        if (serialNumberId is { } serial && serial != Guid.Empty)
        {
            return quantity == 1m
                ? WmsTrackingResult.Ok()
                : WmsTrackingResult.Fail(WmsTrackingRuleNames.QuantityInvalid, "Eine Seriennummer zählt genau ein Stück.");
        }

        return quantity > 0m && quantity <= WmsTrackingLimits.MaxQuantity && decimal.Round(quantity, WmsTrackingLimits.QuantityScale) == quantity
            ? WmsTrackingResult.Ok()
            : WmsTrackingResult.Fail(
                WmsTrackingRuleNames.QuantityInvalid,
                "Die Menge muss grösser als 0 sein und hat höchstens zwei Nachkommastellen.");
    }

    /// <summary>WR-T51, WR-T52: Stufe im Bereich der Richtung und keine Grundstufe.</summary>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="stage">Die Stufe.</param>
    public static WmsTrackingResult CheckCaptureStage(TrackingDirection direction, int stage)
    {
        if (!TrackingStageRules.IsInRange(direction, stage))
        {
            return OutOfRange(direction, stage);
        }

        return TrackingStageRules.IsBaseStage(direction, stage)
            ? WmsTrackingResult.Fail(
                WmsTrackingRuleNames.BaseStageReserved,
                Invariant($"Die Stufe {stage} schreibt nur die Lagerbuchung auf Auftrag."))
            : WmsTrackingResult.Ok();
    }

    private static WmsTrackingResult OutOfRange(TrackingDirection direction, int stage) =>
        WmsTrackingResult.Fail(
            WmsTrackingRuleNames.StageOutOfRange,
            direction == TrackingDirection.Inbound
                ? Invariant($"Die Stufe {stage} gehört nicht zur Einlagerung (20 bis 29).")
                : Invariant($"Die Stufe {stage} gehört nicht zur Auslagerung (30 bis 39)."));

    private static WmsTrackingResult CheckComplete(WmsTrackingEntryData data)
    {
        if (data.OrderId == Guid.Empty || data.TaskId == Guid.Empty || data.ClientId == Guid.Empty || data.ItemId == Guid.Empty)
        {
            return WmsTrackingResult.Fail(
                WmsTrackingRuleNames.EntryIncomplete,
                "Ein Eintrag braucht Auftrag, Etappe, Lagerkunde und Artikel.");
        }

        return Enum.IsDefined(data.Direction)
            ? WmsTrackingResult.Ok()
            : WmsTrackingResult.Fail(WmsTrackingRuleNames.EntryIncomplete, "Unbekannte Richtung des Trackings.");
    }

    private static WmsTrackingEntry Create(
        WmsTrackingEntryData data,
        TrackingSource source,
        Guid? operationId,
        int? legacyId,
        bool isCancelled) =>
        new(WmsTrackingEntryId.New())
        {
            OrderId = data.OrderId,
            TaskId = data.TaskId,
            PositionId = NonEmpty(data.PositionId),
            ClientId = data.ClientId,
            ItemId = data.ItemId,
            SerialNumberId = NonEmpty(data.SerialNumberId),
            Direction = data.Direction,
            Stage = data.Stage,
            Quantity = data.Quantity,
            Source = source,
            OperationId = NonEmpty(operationId),
            RecordedAt = data.RecordedAt,
            RecordedByUserId = NonEmpty(data.RecordedByUserId),
            RecordedByName = Truncate(data.RecordedByName),
            IsCancelled = isCancelled,
            LegacyId = legacyId,
        };

    private void MarkCancelled(Guid? userId, DateTimeOffset at)
    {
        IsCancelled = true;
        CancelledAt = at;
        CancelledByUserId = NonEmpty(userId);
    }

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private static string Truncate(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= WmsTrackingLimits.RecordedByNameMaxLength ? text : text[..WmsTrackingLimits.RecordedByNameMaxLength];
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
