using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Eingabe einer Kundenartikel-Zeile (WR-50).</summary>
/// <param name="ItemId">Kundenartikel (desselben Lagerkunden; prüft die Anwendung).</param>
/// <param name="Quantity">Menge (&gt; 0).</param>
/// <param name="LineTypeNumber">Auftragsart (Liste 1087, <c>wms_line_types</c>).</param>
/// <param name="Room">Raum.</param>
/// <param name="UnitPrice">Preis (nur Information).</param>
/// <param name="Duration">Dauer (<c>decHRPeriod</c>).</param>
public sealed record WmsLineInput(WmsItemId ItemId, decimal Quantity, int LineTypeNumber, string Room, decimal UnitPrice, decimal? Duration);

/// <summary>Feste Auftragsarten der Kundenartikel-Zeilen mit Lagerbewegung (Liste 1087 des WMS).</summary>
public static class WmsLineTypes
{
    /// <summary>Auslagern / Lieferung.</summary>
    public const int Issue = 1;

    /// <summary>Einlagern / Rücknahme.</summary>
    public const int Receipt = 2;

    /// <summary>Richtung einer Auftragsart; <c>null</c> = ohne Lagerbewegung.</summary>
    public static WmsDirection? DirectionOf(int lineTypeNumber) => lineTypeNumber switch
    {
        Issue => WmsDirection.Issue,
        Receipt => WmsDirection.Receipt,
        _ => null,
    };
}

/// <summary>
/// WMS-Teil eines Helios-Auftrags (Tabellen <c>wms_orders</c>, <c>wms_tasks</c>, <c>wms_order_lines</c>; Entwurf
/// «WMS-Kern» 3.9, E-2, E-3). Wurzel mit den Etappen (Sperre, Abgleich) und den Kundenartikel-Zeilen.
/// </summary>
/// <remarks>
/// Die Kundenartikel-Zeilen sind keine Auftragspositionen (E-2). Der Bearbeitungsstand (15/21/25) und die Sperre am
/// Gerät stehen hier, nicht im Auftragsstatus (E-3). Das Repository lädt die Zeilen je Etappe
/// (<c>GetByTaskAsync</c>): Methoden mit einer Etappe ändern nur deren Zeilen.
/// </remarks>
public sealed class WmsOrder : AuditableEntity<WmsOrderId>
{
    private readonly List<WmsTask> _tasks = [];
    private readonly List<WmsOrderLine> _lines = [];

    private WmsOrder(WmsOrderId id)
        : base(id)
    {
    }

    private WmsOrder()
    {
    }

    /// <summary>Helios-Auftrag (eindeutig je Mandant).</summary>
    public Guid OrderId { get; private set; }

    public WmsClientId ClientId { get; private set; }

    public WmsClientBranchId? ClientBranchId { get; private set; }

    public WmsOrderSource Source { get; private set; }

    /// <summary>Vorgangsschlüssel der Anlage (WR-56).</summary>
    public Guid? RequestId { get; private set; }

    /// <summary>Portalkonto der Anlage (Teil 4 B-4).</summary>
    public Guid? PortalAccountId { get; private set; }

    /// <summary>Altsystem <c>tblOrder.intOrderUserID</c> (Teil 4 B-6).</summary>
    public int? LegacyOrderUserId { get; private set; }

    /// <summary>Altsystem <c>tblOrder.intOrderID</c> (WMS).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Zähler der Änderungen (wechselt die Versionsmarke auch bei Änderungen nur an Etappen oder Zeilen).</summary>
    public int Revision { get; private set; }

    public IReadOnlyList<WmsTask> Tasks => _tasks.AsReadOnly();

    /// <summary>Die geladenen Kundenartikel-Zeilen nach Etappe und Reihenfolge.</summary>
    public IReadOnlyList<WmsOrderLine> Lines => _lines.OrderBy(line => line.TaskId).ThenBy(line => line.Sequence).ToList();

    /// <summary>Legt den WMS-Teil eines Auftrags an (WR-50, WR-56).</summary>
    public static WmsOrder Create(
        WmsOrderId id,
        Guid orderId,
        WmsClientId clientId,
        WmsClientBranchId? branchId,
        WmsOrderSource source,
        Guid? requestId,
        Guid? portalAccountId = null,
        int? legacyOrderUserId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Lagerauftrag braucht eine Id.", nameof(id));
        }

        if (orderId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.OrderRequired, "Ein Lagerauftrag gehört zu einem Auftrag.");
        }

        if (clientId.IsEmpty)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ItemClientRequired, "Ein Lagerauftrag gehört zu einem Lagerkunden.");
        }

        if (!Enum.IsDefined(source))
        {
            throw new ArgumentOutOfRangeException(nameof(source), source, "Unbekannte Herkunft eines Lagerauftrags.");
        }

        return new WmsOrder(id)
        {
            OrderId = orderId,
            ClientId = clientId,
            ClientBranchId = branchId is { IsEmpty: false } branch ? branch : null,
            Source = source,
            RequestId = WmsValues.OptionalId(requestId),
            PortalAccountId = WmsValues.OptionalId(portalAccountId),
            LegacyOrderUserId = legacyOrderUserId,
            LegacyId = legacyId,
        };
    }

    /// <summary>Ändert die Sparte (Maske, Portal).</summary>
    public void ChangeBranch(WmsClientBranchId? branchId)
    {
        ClientBranchId = branchId is { IsEmpty: false } branch ? branch : null;
        Revision++;
    }

    /// <summary>Nimmt eine Helios-Etappe auf.</summary>
    public WmsTask AddTask(Guid taskId, int? legacyId = null)
    {
        if (taskId == Guid.Empty)
        {
            throw new ArgumentException("Eine Etappe braucht eine Id.", nameof(taskId));
        }

        if (_tasks.Exists(task => task.TaskId == taskId))
        {
            throw new BusinessRuleViolationException(WmsRuleNames.TaskExists, "Die Etappe gehört schon zu diesem Lagerauftrag.");
        }

        var task = new WmsTask(Guid.CreateVersion7(), Id, OrderId, taskId, legacyId);
        _tasks.Add(task);
        Revision++;
        return task;
    }

    /// <summary>
    /// Fügt eine Kundenartikel-Zeile an (WR-50): Menge &gt; 0 (zusätzliche Zeilen und übernommene ab 0), Auftragsart
    /// &gt; 0, Reihenfolge am Ende der Etappe.
    /// </summary>
    public WmsOrderLine AddLine(Guid taskId, WmsLineInput input, bool isAdditional = false, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var task = GetTask(taskId);
        var sequence = _lines.Where(line => line.TaskId == task.TaskId).Select(line => line.Sequence).DefaultIfEmpty(0).Max() + 1;
        var line = new WmsOrderLine(WmsOrderLineId.New(), Id, OrderId, task.TaskId, sequence, isAdditional, legacyId);
        line.Apply(input, allowZero: isAdditional || legacyId is not null);
        _lines.Add(line);
        Revision++;
        return line;
    }

    /// <summary>Ändert eine Zeile (WR-50: nur Stand 15 und ohne gelieferte Menge).</summary>
    public void UpdateLine(WmsOrderLineId id, WmsLineInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var line = ChangeableLine(id);
        line.Apply(input, allowZero: line.IsAdditional);
        Revision++;
    }

    /// <summary>Entfernt eine Zeile (weich; WR-50: nur Stand 15 und ohne gelieferte Menge).</summary>
    public void RemoveLine(WmsOrderLineId id)
    {
        _lines.Remove(ChangeableLine(id));
        Revision++;
    }

    /// <summary>
    /// Sperrt eine Etappe für eine Richtung (Annehmen, WR-51): nur frei oder vom selben Benutzer gesperrt, und nur mit
    /// Zeilen der Richtung im Stand &lt; 25. Die Zeilen der Richtung gehen auf 21. Eine fremde Sperre übernimmt auch ein
    /// Administrator nicht (er hebt sie mit <see cref="Release"/> auf).
    /// </summary>
    /// <param name="taskId">Die Helios-Etappe.</param>
    /// <param name="userId">Der Benutzer.</param>
    /// <param name="direction">Die Richtung.</param>
    /// <param name="at">Zeitpunkt.</param>
    /// <param name="isAdministrator">Administrator (für die Meldung ohne Bedeutung; vorgesehen für Teil 3).</param>
    public void Lock(Guid taskId, Guid userId, WmsDirection direction, DateTimeOffset at, bool isAdministrator)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Die Sperre braucht einen Benutzer.", nameof(userId));
        }

        var task = GetTask(taskId);
        if (task.LockedByUserId is { } holder && holder != userId)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.TaskLocked, "Die Etappe ist in Bearbeitung eines anderen Benutzers.");
        }

        var open = LinesOf(task.TaskId, direction).Where(line => line.ProcessingState != WmsProcessingState.Completed).ToList();
        if (open.Count == 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.TaskCompleted, "Die Etappe ist in dieser Richtung abgeschlossen.");
        }

        if (task.LockedDirection is { } previous && previous != direction)
        {
            SetState(LinesOf(task.TaskId, previous), WmsProcessingState.InProgress, WmsProcessingState.Open);
        }

        task.SetLock(userId, direction, at);
        foreach (var line in open)
        {
            line.SetState(WmsProcessingState.InProgress);
        }

        Revision++;
    }

    /// <summary>
    /// Hebt die Sperre auf (Abbrechen, WR-51): nur der Sperrende, ein Administrator immer. Zeilen der Richtung im Stand
    /// 21 gehen auf 15. Ohne Sperre in dieser Richtung ändert sich nichts (wiederholbar).
    /// </summary>
    public void Release(Guid taskId, Guid userId, WmsDirection direction, bool isAdministrator)
    {
        var task = GetTask(taskId);
        if (task.LockedByUserId is null || task.LockedDirection != direction)
        {
            return;
        }

        if (task.LockedByUserId != userId && !isAdministrator)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.TaskLocked, "Nur der Sperrende oder ein Administrator kann die Bearbeitung abbrechen.");
        }

        SetState(LinesOf(task.TaskId, direction), WmsProcessingState.InProgress, WmsProcessingState.Open);
        task.ClearLock();
        Revision++;
    }

    /// <summary>Erhöht die gelieferte Menge einer Zeile (Abschluss auf Auftrag, WR-53, WR-54).</summary>
    public void RecordDelivery(WmsOrderLineId lineId, decimal quantity)
    {
        var line = Line(lineId);
        line.SetDelivered(line.DeliveredQuantity + WmsValues.PositiveQuantity(quantity, "Menge"));
        Revision++;
    }

    /// <summary>Setzt die gelieferte Menge einer Zeile (Tracking, Teil 5 WR-T63; Übernahme).</summary>
    public void SetDeliveredQuantity(WmsOrderLineId lineId, decimal quantity)
    {
        Line(lineId).SetDelivered(WmsValues.Quantity(quantity, "Gelieferte Menge"));
        Revision++;
    }

    /// <summary>Schliesst eine Richtung ab (WR-53, WR-54): alle Zeilen der Richtung → 25; die Sperre der Richtung ist frei.</summary>
    public void CompleteDirection(Guid taskId, WmsDirection direction)
    {
        var task = GetTask(taskId);
        SetState(LinesOf(task.TaskId, direction), null, WmsProcessingState.Completed);
        if (task.LockedDirection == direction)
        {
            task.ClearLock();
        }

        Revision++;
    }

    /// <summary>Schliesst den Lagerauftrag einer Etappe ab (WR-59): alle Kundenartikel-Zeilen → 25, Sperre frei.</summary>
    public void CloseTask(Guid taskId, DateTimeOffset at)
    {
        var task = GetTask(taskId);
        SetState(_lines.Where(line => line.TaskId == task.TaskId), null, WmsProcessingState.Completed);
        task.ClearLock();
        task.Close(at);
        Revision++;
    }

    /// <summary>Stand der Nachmeldung des Etappenstatus (WR-61).</summary>
    public void MarkTaskStatusSync(Guid taskId, SyncState state, string? note = null)
    {
        GetTask(taskId).SetStatusSync(state, note);
        Revision++;
    }

    /// <summary>Die Etappe; fehlt sie, <see cref="WmsRuleNames.TaskNotFound"/>.</summary>
    public WmsTask GetTask(Guid taskId) =>
        _tasks.Find(task => task.TaskId == taskId)
        ?? throw new BusinessRuleViolationException(WmsRuleNames.TaskNotFound, "Die Etappe gehört nicht zu diesem Lagerauftrag.");

    /// <summary>Die geladenen Zeilen einer Etappe und Richtung nach Reihenfolge.</summary>
    public IReadOnlyList<WmsOrderLine> LinesOf(Guid taskId, WmsDirection direction) =>
        _lines.Where(line => line.TaskId == taskId && line.Direction == direction).OrderBy(line => line.Sequence).ToList();

    private static void SetState(IEnumerable<WmsOrderLine> lines, WmsProcessingState? from, WmsProcessingState to)
    {
        foreach (var line in lines.Where(line => from is null || line.ProcessingState == from))
        {
            line.SetState(to);
        }
    }

    private WmsOrderLine Line(WmsOrderLineId id) =>
        _lines.Find(line => line.Id == id)
        ?? throw new BusinessRuleViolationException(WmsRuleNames.LineNotFound, "Die Zeile gehört nicht zu diesem Lagerauftrag.");

    private WmsOrderLine ChangeableLine(WmsOrderLineId id)
    {
        var line = Line(id);
        return line.ProcessingState == WmsProcessingState.Open && line.DeliveredQuantity == 0m
            ? line
            : throw new BusinessRuleViolationException(
                WmsRuleNames.LineNotChangeable,
                "Die Zeile ist in Bearbeitung, abgeschlossen oder schon geliefert und lässt sich nicht mehr ändern.");
    }
}

/// <summary>WMS-Teil einer Helios-Etappe (<c>wms_tasks</c>): Sperre am Gerät und Abgleich des Etappenstatus.</summary>
public sealed class WmsTask : AuditableEntity<Guid>
{
    internal WmsTask(Guid id, WmsOrderId wmsOrderId, Guid orderId, Guid taskId, int? legacyId)
        : base(id)
    {
        WmsOrderId = wmsOrderId;
        OrderId = orderId;
        TaskId = taskId;
        LegacyId = legacyId;
    }

    private WmsTask()
    {
    }

    public WmsOrderId WmsOrderId { get; private set; }

    /// <summary>Helios-Auftrag.</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Helios-Etappe (eindeutig je Mandant).</summary>
    public Guid TaskId { get; private set; }

    public Guid? LockedByUserId { get; private set; }

    public DateTimeOffset? LockedAt { get; private set; }

    public WmsDirection? LockedDirection { get; private set; }

    /// <summary>Nachmeldung des Etappenstatus (WR-61): 0 keine, 1 offen, 2 erledigt, 3 abgelehnt.</summary>
    public SyncState TaskStatusSync { get; private set; }

    /// <summary>Regelname der Ablehnung bzw. Grund.</summary>
    public string SyncNote { get; private set; } = string.Empty;

    /// <summary>Abgeschlossen mit «Lagerauftrag abschliessen» (WR-59).</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Altsystem <c>intOrderTaskID</c> (WMS).</summary>
    public int? LegacyId { get; private set; }

    internal void SetLock(Guid userId, WmsDirection direction, DateTimeOffset at)
    {
        LockedByUserId = userId;
        LockedDirection = direction;
        LockedAt = at;
    }

    internal void ClearLock()
    {
        LockedByUserId = null;
        LockedDirection = null;
        LockedAt = null;
    }

    internal void Close(DateTimeOffset at) => ClosedAt = at;

    internal void SetStatusSync(SyncState state, string? note)
    {
        TaskStatusSync = state;
        SyncNote = WmsValues.Truncate(note, WmsValues.SyncNoteMaxLength);
    }
}

/// <summary>Kundenartikel-Zeile einer Etappe (<c>wms_order_lines</c>; E-2).</summary>
public sealed class WmsOrderLine : AuditableEntity<WmsOrderLineId>
{
    internal WmsOrderLine(WmsOrderLineId id, WmsOrderId wmsOrderId, Guid orderId, Guid taskId, int sequence, bool isAdditional, int? legacyId)
        : base(id)
    {
        WmsOrderId = wmsOrderId;
        OrderId = orderId;
        TaskId = taskId;
        Sequence = sequence;
        IsAdditional = isAdditional;
        LegacyId = legacyId;
        ProcessingState = WmsProcessingState.Open;
    }

    private WmsOrderLine()
    {
    }

    public WmsOrderId WmsOrderId { get; private set; }

    /// <summary>Helios-Auftrag.</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Helios-Etappe.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Reihenfolge in der Etappe, ab 1.</summary>
    public int Sequence { get; private set; }

    public WmsItemId ItemId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal DeliveredQuantity { get; private set; }

    /// <summary>Preis (<c>decPrice</c>, nur Information).</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>Dauer (<c>decHRPeriod</c>).</summary>
    public decimal? Duration { get; private set; }

    /// <summary>Auftragsart (Liste 1087): 1 Auslagern, 2 Einlagern, übrige ohne Lagerbewegung.</summary>
    public int LineTypeNumber { get; private set; }

    public string Room { get; private set; } = string.Empty;

    public WmsProcessingState ProcessingState { get; private set; }

    /// <summary>Fremdartikel am Gerät erfasst (WR-53).</summary>
    public bool IsAdditional { get; private set; }

    /// <summary>Altsystem <c>intOrderDID</c> (WMS).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Richtung der Auftragsart; <c>null</c> ohne Lagerbewegung.</summary>
    public WmsDirection? Direction => WmsLineTypes.DirectionOf(LineTypeNumber);

    /// <summary>Offene Menge: Menge − gelieferte Menge, nie unter 0 (WR-53, WR-62).</summary>
    public decimal OpenQuantity => Math.Max(0m, Quantity - DeliveredQuantity);

    internal void Apply(WmsLineInput input, bool allowZero)
    {
        if (input.ItemId.IsEmpty)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ItemNotFound, "Bitte einen Kundenartikel wählen.");
        }

        if (input.LineTypeNumber <= 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.LineTypeUnknown, "Bitte eine Auftragsart wählen.");
        }

        ItemId = input.ItemId;
        Quantity = allowZero ? WmsValues.Quantity(input.Quantity, "Menge") : WmsValues.PositiveQuantity(input.Quantity, "Menge");
        LineTypeNumber = input.LineTypeNumber;
        Room = WmsValues.Text(input.Room, WmsValues.RoomMaxLength, "Raum");
        UnitPrice = WmsValues.NonNegative(input.UnitPrice, WmsValues.MaxMoney, WmsValues.Scale, "Preis");
        Duration = input.Duration is { } duration ? WmsValues.Quantity(duration, "Dauer") : null;
    }

    internal void SetDelivered(decimal quantity) => DeliveredQuantity = quantity;

    internal void SetState(WmsProcessingState state) => ProcessingState = state;
}

/// <summary>Auftragsart der Kundenartikel-Zeilen (<c>wms_line_types</c>; Liste 1087 des WMS, 3.9).</summary>
public sealed class WmsLineType : AuditableEntity<Guid>
{
    private WmsLineType(Guid id)
        : base(id)
    {
    }

    private WmsLineType()
    {
    }

    /// <summary>Nummer (eindeutig je Mandant).</summary>
    public int Number { get; private set; }

    /// <summary>Buchstabe des Lieferscheins (z. B. «LN»).</summary>
    public string Letter { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? TranslationsJson { get; private set; }

    /// <summary>Löst eine Auslagerung aus (Art 1).</summary>
    public bool CausesIssue { get; private set; }

    /// <summary>Löst eine Einlagerung aus (Art 2).</summary>
    public bool CausesReceipt { get; private set; }

    /// <summary>Legt eine Auftragsart an.</summary>
    public static WmsLineType Create(Guid id, int number, string letter, string name, string? translationsJson, bool causesIssue, bool causesReceipt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Eine Auftragsart braucht eine Id.", nameof(id));
        }

        if (number <= 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.LineTypeUnknown, "Die Nummer der Auftragsart muss grösser als 0 sein.");
        }

        var type = new WmsLineType(id) { Number = number };
        type.Update(letter, name, translationsJson, causesIssue, causesReceipt);
        return type;
    }

    /// <summary>Ändert Buchstabe, Name und Wirkung.</summary>
    public void Update(string letter, string name, string? translationsJson, bool causesIssue, bool causesReceipt)
    {
        if (causesIssue && causesReceipt)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.LineTypeUnknown, "Eine Auftragsart lagert entweder aus oder ein.");
        }

        Letter = WmsValues.Text(letter, WmsValues.LetterMaxLength, "Buchstabe");
        Name = WmsValues.RequiredText(name, WmsValues.GroupNameMaxLength, WmsRuleNames.LineTypeUnknown, "Name");
        TranslationsJson = WmsTranslations.Normalize(translationsJson);
        CausesIssue = causesIssue;
        CausesReceipt = causesReceipt;
    }
}

/// <summary>
/// Ersatz-Ablage eines Dokuments einer Etappe (<c>wms_task_documents</c>, 3.9): Lieferschein WMS und Anhänge aus dem
/// Portal, solange keine Dokumentablage angeschlossen ist (<c>IWmsDocumentArchive</c>).
/// </summary>
public sealed class WmsTaskDocument : AuditableEntity<Guid>
{
    private WmsTaskDocument(Guid id)
        : base(id)
    {
    }

    private WmsTaskDocument()
    {
    }

    public Guid OrderId { get; private set; }

    public Guid TaskId { get; private set; }

    public WmsTaskDocumentKind Kind { get; private set; }

    public WmsFileId FileId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    /// <summary>Gesetzt, sobald die Dokumentablage die Datei übernommen hat.</summary>
    public Guid? ArchivedDocumentId { get; private set; }

    /// <summary>Legt ein Dokument ab (Inhalt schon in <c>wms_files</c>).</summary>
    public static WmsTaskDocument Create(Guid id, Guid orderId, Guid taskId, WmsTaskDocumentKind kind, WmsFileId fileId, string fileName)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || taskId == Guid.Empty || fileId.IsEmpty)
        {
            throw new ArgumentException("Dokument, Auftrag, Etappe und Datei brauchen eine Id.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art eines Dokuments.");
        }

        return new WmsTaskDocument(id)
        {
            OrderId = orderId,
            TaskId = taskId,
            Kind = kind,
            FileId = fileId,
            FileName = WmsValues.Truncate(fileName, WmsValues.NameMaxLength),
        };
    }

    /// <summary>Die Dokumentablage hat die Datei übernommen.</summary>
    public void MarkArchived(Guid archivedDocumentId) => ArchivedDocumentId = WmsValues.OptionalId(archivedDocumentId);
}
