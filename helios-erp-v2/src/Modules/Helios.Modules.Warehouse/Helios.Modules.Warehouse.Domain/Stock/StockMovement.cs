using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>
/// Was eine Buchung für eine Zeile des Journals festhält (Entwurf «Lager» 8.3; (Gesamtplan) ohne
/// <c>NeedsRentSync</c>: das Mietkonto bucht in derselben Speicherung über <c>IRentLedger</c>).
/// </summary>
/// <param name="BookingId">Der Vorgang; mit <paramref name="LineNumber"/> eindeutig (R-L35).</param>
/// <param name="LineNumber">Zeile im Vorgang, ab 1.</param>
/// <param name="Kind">Art der Bewegung.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Menge &gt; 0; 0 und negativ nur aus der Übernahme (G-W11).</param>
/// <param name="FromLocationId">Quelle (Auslagern, Umlagern).</param>
/// <param name="FromPath">Pfad der Quelle zum Zeitpunkt der Buchung.</param>
/// <param name="ToLocationId">Ziel (Einlagern, Umlagern).</param>
/// <param name="ToPath">Pfad des Ziels zum Zeitpunkt der Buchung.</param>
/// <param name="ValueDate">Valuta.</param>
/// <param name="BookedByUserId">Buchender Benutzer.</param>
/// <param name="CustomerId">Kunde (bei Auftrag).</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="PositionId">Auftragsposition.</param>
/// <param name="IsReturn">Rücknahme (R-L33, R-L34).</param>
/// <param name="Origin">Herkunft.</param>
/// <param name="InventoryRunId">Inventurlauf der Korrektur (R-L44).</param>
/// <param name="Text">Beschreibung (R-L20, R-L25).</param>
/// <param name="NeedsOrderSync">Die Bewegung wird dem Auftrag nachgemeldet (<see cref="SyncState.Pending"/>).</param>
public sealed record StockMovementDraft(
    Guid BookingId,
    int LineNumber,
    StockMovementKind Kind,
    Guid ItemId,
    decimal Quantity,
    StorageLocationId? FromLocationId,
    string FromPath,
    StorageLocationId? ToLocationId,
    string ToPath,
    DateOnly ValueDate,
    Guid? BookedByUserId,
    Guid? CustomerId,
    Guid? OrderId,
    Guid? TaskId,
    Guid? PositionId,
    bool IsReturn,
    StockMovementOrigin Origin,
    Guid? InventoryRunId,
    string Text,
    bool NeedsOrderSync);

/// <summary>
/// Lagerbewegung (Tabelle <c>warehouse.stock_movements</c>, nur Einfügen; Altsystem
/// <c>tblWarehouseJournal</c>; Entwurf «Lager» 3.3). Unveränderlich bis auf den Stand der
/// Nachmeldung an den Auftrag (3.6) mit Versuchszähler und Zeitpunkt des letzten Versuchs
/// (<see cref="StockSyncRules"/>).
/// </summary>
/// <remarks>
/// Ort und Pfad stehen für jeden Ort, auch für Container und Liftvans (im Original nur für Fächer,
/// F-L16). Die Prüfungen von Ort, Menge und Beschreibung gelten nicht für übernommene Zeilen: Das
/// Altsystem führte sie ohne Ort, mit negativer Menge (Korrektur einer Rücknahme) und ohne Text.
/// </remarks>
public sealed class StockMovement : Entity<StockMovementId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    private StockMovement(StockMovementId id)
        : base(id)
    {
    }

    private StockMovement()
    {
    }

    public Guid BookingId { get; private set; }

    public int LineNumber { get; private set; }

    public StockMovementKind Kind { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>Menge; negativ nur aus der Übernahme.</summary>
    public decimal Quantity { get; private set; }

    public StorageLocationId? FromLocationId { get; private set; }

    public StorageLocationId? ToLocationId { get; private set; }

    /// <summary>Momentaufnahme des Pfads der Quelle (spätere Umbenennungen ändern ihn nicht).</summary>
    public string FromPath { get; private set; } = string.Empty;

    /// <summary>Momentaufnahme des Pfads des Ziels.</summary>
    public string ToPath { get; private set; } = string.Empty;

    /// <summary>Valuta.</summary>
    public DateOnly ValueDate { get; private set; }

    /// <summary>Zeitpunkt der Buchung.</summary>
    public DateTimeOffset BookedAt { get; private set; }

    public Guid? BookedByUserId { get; private set; }

    /// <summary>Name des Buchenden; nur aus der Übernahme.</summary>
    public string BookedByName { get; private set; } = string.Empty;

    public Guid? CustomerId { get; private set; }

    public Guid? OrderId { get; private set; }

    public Guid? TaskId { get; private set; }

    public Guid? PositionId { get; private set; }

    /// <summary>Rücknahme (R-L33).</summary>
    public bool IsReturn { get; private set; }

    public StockMovementOrigin Origin { get; private set; }

    /// <summary>Inventurlauf der Korrektur (R-L44).</summary>
    public InventoryRunId? InventoryRunId { get; private set; }

    /// <summary>Beschreibung.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>Stand der Nachmeldung an den Auftrag.</summary>
    public SyncState OrderSync { get; private set; }

    /// <summary>
    /// Abgelehnt: Regelname der Ablehnung durch den Auftrag. Offen nach einem Fehlschlag: Grund des
    /// letzten gescheiterten Versuchs als kurzer Code (<see cref="StockSyncRules.ReasonCode"/>), leer,
    /// wenn er nicht bekannt ist. Erledigt: leer.
    /// </summary>
    public string SyncNote { get; private set; } = string.Empty;

    /// <summary>
    /// Zahl der gescheiterten Versuche, die offene Nachmeldung dem Auftrag zu melden (Abgleich); 0 ohne
    /// Fehlschlag, höchstens <see cref="StockSyncRules.MaxAttempts"/>.
    /// </summary>
    public int SyncAttempts { get; private set; }

    /// <summary>Zeitpunkt des letzten gescheiterten Versuchs; leer ohne Fehlschlag.</summary>
    public DateTimeOffset? LastSyncAttemptAt { get; private set; }

    /// <summary>Altsystem <c>intJournalID</c>; nur übernommene Zeilen.</summary>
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

    /// <summary>Hält eine Bewegung fest.</summary>
    /// <param name="id">Neue Id.</param>
    /// <param name="draft">Die Angaben der Zeile.</param>
    /// <param name="bookedAt">Zeitpunkt der Buchung.</param>
    /// <param name="legacyId">Nur Übernahme: <c>intJournalID</c>.</param>
    /// <param name="bookedByName">Nur Übernahme: Name des Buchenden.</param>
    public static StockMovement Record(StockMovementId id, StockMovementDraft draft, DateTimeOffset bookedAt, int? legacyId = null, string bookedByName = "")
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Bewegung braucht eine Id.", nameof(id));
        }

        if (draft.BookingId == Guid.Empty || draft.LineNumber < 1)
        {
            throw new ArgumentException("Eine Bewegung braucht einen Vorgang und eine Zeilennummer ab 1.", nameof(draft));
        }

        if (draft.ItemId == Guid.Empty)
        {
            throw new ArgumentException("Eine Bewegung braucht einen Artikel.", nameof(draft));
        }

        if (!Enum.IsDefined(draft.Kind) || !Enum.IsDefined(draft.Origin))
        {
            throw new ArgumentOutOfRangeException(nameof(draft), "Unbekannte Art oder Herkunft der Bewegung.");
        }

        var imported = draft.Origin == StockMovementOrigin.Migration;
        CheckQuantity(draft.Quantity, imported);
        if (!imported)
        {
            CheckLocations(draft);
        }

        var text = (draft.Text ?? string.Empty).Trim();
        if (!imported && (text.Length == 0 || text.Length > WarehouseValues.MovementTextMaxLength))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.MovementTextInvalid,
                $"Die Beschreibung ist Pflicht und hat höchstens {WarehouseValues.MovementTextMaxLength} Zeichen.");
        }

        return new StockMovement(id)
        {
            BookingId = draft.BookingId,
            LineNumber = draft.LineNumber,
            Kind = draft.Kind,
            ItemId = draft.ItemId,
            Quantity = draft.Quantity,
            FromLocationId = draft.FromLocationId,
            ToLocationId = draft.ToLocationId,
            FromPath = draft.FromLocationId is null && !imported ? string.Empty : WarehouseValues.Truncate(draft.FromPath, WarehouseValues.PathMaxLength),
            ToPath = draft.ToLocationId is null && !imported ? string.Empty : WarehouseValues.Truncate(draft.ToPath, WarehouseValues.PathMaxLength),
            ValueDate = draft.ValueDate,
            BookedAt = bookedAt,
            BookedByUserId = NonEmpty(draft.BookedByUserId),
            BookedByName = WarehouseValues.Truncate(bookedByName, WarehouseValues.UserNameMaxLength),
            CustomerId = NonEmpty(draft.CustomerId),
            OrderId = NonEmpty(draft.OrderId),
            TaskId = NonEmpty(draft.TaskId),
            PositionId = NonEmpty(draft.PositionId),
            IsReturn = draft.IsReturn,
            Origin = draft.Origin,
            InventoryRunId = NonEmpty(draft.InventoryRunId) is { } run ? Inventory.InventoryRunId.From(run) : null,
            Text = WarehouseValues.Truncate(text, WarehouseValues.MovementTextMaxLength),
            OrderSync = draft.NeedsOrderSync ? SyncState.Pending : SyncState.None,
            LegacyId = legacyId,
        };
    }

    /// <summary>
    /// Ergebnis der Nachmeldung an den Auftrag (3.6: nur 1 → 2 oder 3). Derselbe Stand noch einmal
    /// ändert nur die Notiz; ein anderer Übergang wird abgelehnt.
    /// </summary>
    /// <param name="state"><see cref="SyncState.Done"/> oder <see cref="SyncState.Rejected"/>.</param>
    /// <param name="note">Regelname der Ablehnung.</param>
    public void MarkOrderSync(SyncState state, string? note = null)
    {
        if (state is not (SyncState.Done or SyncState.Rejected))
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "Die Nachmeldung endet mit «erledigt» oder «abgelehnt».");
        }

        if (OrderSync != SyncState.Pending && OrderSync != state)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.MovementSyncNotPending,
                "Für diese Bewegung ist keine Nachmeldung an den Auftrag offen.");
        }

        OrderSync = state;
        SyncNote = WarehouseValues.Truncate(note, WarehouseValues.SyncNoteMaxLength);
    }

    /// <summary>
    /// Hält einen gescheiterten Versuch der Nachmeldung fest (Abgleich): Der Zähler steigt bis
    /// <see cref="StockSyncRules.MaxAttempts"/>, danach bleibt die Bewegung stehen
    /// (<see cref="StockSyncRules.IsStalled"/>). Nur für offene Nachmeldungen.
    /// </summary>
    /// <param name="at">Zeitpunkt des Versuchs.</param>
    /// <param name="reason">
    /// Grund als kurzer Code (Regelname oder Fehlercode, nie der Text einer Meldung); er steht danach in
    /// <see cref="SyncNote"/>, damit der Fachbereich die Ursache einer stehen gebliebenen Bewegung
    /// ablesen kann. Leer = nicht bekannt, der bisherige Grund bleibt.
    /// </param>
    public void RecordSyncFailure(DateTimeOffset at, string? reason = null)
    {
        EnsureSyncPending();
        if (SyncAttempts < StockSyncRules.MaxAttempts)
        {
            SyncAttempts++;
        }

        LastSyncAttemptAt = at;
        NoteReason(reason);
    }

    /// <summary>
    /// Merkt den Grund eines gescheiterten Aufrufs vor, ohne einen Fehlschlag zu zählen: Die Bewegung
    /// stand mit anderen in einem Aufruf, der unerwartet gescheitert ist
    /// (<see cref="StockSyncRules.IsUnexpected"/>); an welcher es lag, zeigt erst der nächste Lauf, der
    /// sie allein meldet. Nur für offene Nachmeldungen.
    /// </summary>
    /// <param name="reason">Grund als kurzer Code.</param>
    public void NoteSyncSuspicion(string reason)
    {
        EnsureSyncPending();
        NoteReason(reason);
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private void EnsureSyncPending()
    {
        if (OrderSync != SyncState.Pending)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.MovementSyncNotPending,
                "Für diese Bewegung ist keine Nachmeldung an den Auftrag offen.");
        }
    }

    private void NoteReason(string? reason)
    {
        var code = StockSyncRules.ReasonCode(reason);
        if (code.Length > 0)
        {
            SyncNote = code;
        }
    }

    // Ausserhalb der Übernahme ist die Menge grösser als 0 (R-L20). Die Übernahme hält das Journal des
    // Originals fest, wie es ist: auch negative Mengen (G-W11) und Zeilen mit Menge 0 (sie ändern keine
    // Summe, R-L50); sonst bräche eine einzige solche Zeile die ganze Übernahme ab.
    private static void CheckQuantity(decimal quantity, bool imported)
    {
        var valid = Math.Abs(quantity) <= WarehouseValues.MaxQuantity
            && WarehouseValues.HasValidScale(quantity)
            && (quantity > 0m || imported);
        if (!valid)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.MovementQuantityInvalid,
                "Die Menge einer Bewegung muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
        }
    }

    private static void CheckLocations(StockMovementDraft draft)
    {
        var from = draft.FromLocationId is { IsEmpty: false };
        var to = draft.ToLocationId is { IsEmpty: false };
        var valid = draft.Kind switch
        {
            StockMovementKind.Inbound => to && draft.FromLocationId is null,
            StockMovementKind.Outbound => from && draft.ToLocationId is null,
            StockMovementKind.Transfer => from && to && draft.FromLocationId != draft.ToLocationId,
            _ => false,
        };

        if (!valid)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.MovementLocationInvalid,
                "Einlagern braucht ein Ziel, Auslagern eine Quelle, Umlagern Quelle und Ziel (verschieden).");
        }
    }
}
