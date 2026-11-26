using Helios.Modules.Tablet.Domain.Format;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Transfers;

/// <summary>
/// Technischer Stand einer Etappe in der Schnittstelle (Tabelle <c>tablet.task_transfers</c>, Entwurf
/// 3.2; Vorbild <c>xst_trtMOLogDetail</c>). Der fachliche Übertragungsstatus bleibt
/// <c>OrderTask.TransferStatus</c> im Auftrag. Eine Etappe mit <see cref="PendingFileId"/> wird von
/// keinem Lauf gewählt (kein doppeltes Senden, 5.2). Das Zurückziehen vom Tablet baut Helios nicht
/// (Reg. C-074); es gibt darum keine Marke dafür.
/// </summary>
public sealed class TabletTaskTransfer : AuditableEntity<Guid>
{
    /// <summary>Höchstlänge des letzten Fehlers.</summary>
    public const int LastErrorMaxLength = 1000;

    private TabletTaskTransfer(Guid id, Guid taskId, int orderNumber, int taskNumber)
        : base(id)
    {
        TaskId = taskId;
        OrderNumber = orderNumber;
        TaskNumber = taskNumber;
        ExternalOrderId = Format.ExternalOrderId.Format(orderNumber, taskNumber);
    }

    private TabletTaskTransfer()
    {
        ExternalOrderId = string.Empty;
    }

    /// <summary>Die Etappe (Modul Auftrag); eindeutig.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Kennung <c>ORDER_ID</c>; eindeutig.</summary>
    public string ExternalOrderId { get; private set; }

    /// <summary>Auftragsnummer (Abschrift für Anzeige und Suche).</summary>
    public int OrderNumber { get; private set; }

    /// <summary>Etappennummer (Abschrift).</summary>
    public int TaskNumber { get; private set; }

    /// <summary>Erzeugte Datei, deren Status 5 noch aussteht (5.2 Schritt 6).</summary>
    public Guid? PendingFileId { get; private set; }

    /// <summary>Zuletzt gesendete Datei.</summary>
    public Guid? LastSentFileId { get; private set; }

    /// <summary>Zeitpunkt des letzten Sendens (UTC).</summary>
    public DateTime? LastSentAt { get; private set; }

    /// <summary>Hash über <c>ORDER</c>, <c>ORDER_SUPPLEMENT</c> und <c>POSITION</c> der Etappe beim letzten Senden.</summary>
    public string? LastSentHash { get; private set; }

    /// <summary>Wie oft die Etappe gesendet wurde.</summary>
    public int SendCount { get; private set; }

    /// <summary>Zuletzt verbuchte Rückdatei.</summary>
    public Guid? LastReturnMessageId { get; private set; }

    /// <summary>Zeitpunkt der letzten Verbuchung (UTC).</summary>
    public DateTime? LastReturnAt { get; private set; }

    /// <summary>Wie viele Rückdateien verbucht wurden.</summary>
    public int ReturnCount { get; private set; }

    /// <summary>Letzter Grund, warum nicht gesendet wurde (z. B. «Kein Teamleiter»); ohne Inhalte.</summary>
    public string? LastError { get; private set; }

    /// <summary><c>true</c>, solange eine erzeugte Datei auf den Status 5 wartet.</summary>
    public bool IsPending => PendingFileId is not null;

    /// <summary>Legt den Stand einer Etappe an.</summary>
    public static TabletTaskTransfer Create(Guid id, Guid taskId, int orderNumber, int taskNumber)
    {
        if (id == Guid.Empty || taskId == Guid.Empty)
        {
            throw new ArgumentException("Id und Etappe sind Pflicht.", nameof(id));
        }

        return new TabletTaskTransfer(id, taskId, orderNumber, taskNumber);
    }

    /// <summary>Die Datei ist erzeugt (5.2 Schritt 4).</summary>
    /// <exception cref="InvalidOperationException">Es ist bereits eine Datei unterwegs.</exception>
    public void SetPending(Guid fileId)
    {
        if (fileId == Guid.Empty)
        {
            throw new ArgumentException("Die Datei fehlt.", nameof(fileId));
        }

        if (PendingFileId is { } pending && pending != fileId)
        {
            throw new InvalidOperationException("Für die Etappe ist bereits eine Datei unterwegs.");
        }

        PendingFileId = fileId;
    }

    /// <summary>Status 5 ist gesetzt (5.2 Schritt 6): Die Datei gilt als gesendet.</summary>
    public void ConfirmSent(DateTime sentAt, string contentHash)
    {
        if (PendingFileId is not { } fileId)
        {
            throw new InvalidOperationException("Für die Etappe ist keine Datei unterwegs.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(contentHash);
        LastSentFileId = fileId;
        LastSentAt = TabletClock.Utc(sentAt);
        LastSentHash = contentHash;
        SendCount++;
        PendingFileId = null;
        LastError = null;
    }

    /// <summary>Gibt eine erzeugte Datei frei, ohne sie als gesendet zu zählen (gescheitert oder zurückgezogen).</summary>
    public void ClearPending() => PendingFileId = null;

    /// <summary>Eine Rückdatei ist verbucht.</summary>
    public void RecordReturn(Guid messageId, DateTime bookedAt)
    {
        if (messageId == Guid.Empty)
        {
            throw new ArgumentException("Die Rückdatei fehlt.", nameof(messageId));
        }

        LastReturnMessageId = messageId;
        LastReturnAt = TabletClock.Utc(bookedAt);
        ReturnCount++;
    }

    /// <summary>Merkt den Grund, warum nicht gesendet wurde.</summary>
    public void RecordError(string text)
    {
        var value = text?.Trim() ?? string.Empty;
        LastError = value.Length == 0 ? null : value.Length <= LastErrorMaxLength ? value : value[..LastErrorMaxLength];
    }
}

/// <summary>Art eines Ereignisses (Spalte <c>transfer_events.kind</c>).</summary>
public static class TabletTransferEventKinds
{
    /// <summary>Gesendet.</summary>
    public const int Sent = 1;

    /// <summary>Nicht gesendet (mit Grund).</summary>
    public const int NotSent = 2;

    /// <summary>Abgeholt.</summary>
    public const int PickedUp = 3;

    /// <summary>Hängt.</summary>
    public const int Stuck = 4;

    /// <summary>Rückmeldung verbucht.</summary>
    public const int ReturnBooked = 5;

    /// <summary>Rückmeldung mit Warnung.</summary>
    public const int ReturnWithWarnings = 6;

    /// <summary>Fehler.</summary>
    public const int Error = 7;

    /// <summary>Automatisch geschlossen.</summary>
    public const int AutoClosed = 8;

    /// <summary>Duplikat (dieselbe Rückdatei nochmals).</summary>
    public const int Duplicate = 9;

    /// <summary>Bezeichnung für die Spalte «Typ» des Dialogs «Transferstatus».</summary>
    public static string Label(int kind) => kind switch
    {
        Sent => "gesendet",
        NotSent => "nicht gesendet",
        PickedUp => "abgeholt",
        Stuck => "hängt",
        ReturnBooked => "Rückmeldung verbucht",
        ReturnWithWarnings => "Rückmeldung mit Warnung",
        Error => "Fehler",
        AutoClosed => "automatisch geschlossen",
        Duplicate => "Duplikat",
        _ => string.Empty,
    };

    /// <summary><c>true</c> für eine bekannte Art.</summary>
    public static bool IsValid(int kind) => kind is >= Sent and <= Duplicate;
}

/// <summary>
/// Eine Zeile des Dialogs «Transferstatus» (Tabelle <c>tablet.transfer_events</c>). Der Text enthält
/// keine Inhalte der Dateien (keine Namen, Stunden, Telefonnummern).
/// </summary>
public sealed class TabletTransferEvent : AuditableEntity<Guid>
{
    /// <summary>Höchstlänge des Texts.</summary>
    public const int TextMaxLength = 500;

    /// <summary>Höchstlänge des Regelnamens.</summary>
    public const int RuleMaxLength = 80;

    private TabletTransferEvent(Guid id, Guid runId, Guid? taskId, string? externalOrderId, DateTime occurredAt, int kind, string text, string? rule)
        : base(id)
    {
        RunId = runId;
        TaskId = taskId;
        ExternalOrderId = externalOrderId;
        OccurredAt = occurredAt;
        Kind = kind;
        Text = text;
        Rule = rule;
    }

    private TabletTransferEvent()
    {
        Text = string.Empty;
    }

    /// <summary>Der Lauf (Spalte «ID» des Dialogs über <c>RunNumber</c>).</summary>
    public Guid RunId { get; private set; }

    /// <summary>Die Etappe; leer bei Ereignissen einer Liste.</summary>
    public Guid? TaskId { get; private set; }

    /// <summary>Kennung <c>ORDER_ID</c>; leer bei Ereignissen einer Liste.</summary>
    public string? ExternalOrderId { get; private set; }

    /// <summary>Zeitpunkt (UTC).</summary>
    public DateTime OccurredAt { get; private set; }

    /// <summary>Art (<see cref="TabletTransferEventKinds"/>).</summary>
    public int Kind { get; private set; }

    /// <summary>Bemerkung ohne Inhalte, z. B. «300-00001-A1 erfolgreich übermittelt!».</summary>
    public string Text { get; private set; }

    /// <summary>Regelname des Grunds (<see cref="TabletRules"/>) oder leer.</summary>
    public string? Rule { get; private set; }

    /// <summary>Hält ein Ereignis fest.</summary>
    public static TabletTransferEvent Record(Guid id, Guid runId, Guid? taskId, string? externalOrderId, DateTime occurredAt, int kind, string text, string? rule = null)
    {
        if (id == Guid.Empty || runId == Guid.Empty)
        {
            throw new ArgumentException("Id und Lauf des Ereignisses sind Pflicht.", nameof(id));
        }

        if (!TabletTransferEventKinds.IsValid(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art des Ereignisses.");
        }

        var value = text?.Trim() ?? string.Empty;
        if (value.Length > TextMaxLength)
        {
            value = value[..TextMaxLength];
        }

        var orderId = string.IsNullOrWhiteSpace(externalOrderId) ? null : externalOrderId.Trim();
        if (orderId is { Length: > Format.ExternalOrderId.MaxLength })
        {
            orderId = orderId[..Format.ExternalOrderId.MaxLength];
        }

        var ruleName = string.IsNullOrWhiteSpace(rule) ? null : rule.Trim();
        if (ruleName is { Length: > RuleMaxLength })
        {
            ruleName = ruleName[..RuleMaxLength];
        }

        return new TabletTransferEvent(id, runId, taskId, orderId, TabletClock.Utc(occurredAt), kind, value, ruleName);
    }
}
