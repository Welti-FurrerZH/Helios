using Helios.Modules.Tablet.Domain.Employees;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Common;

// Datenzugriff des Moduls (Entwurf 8.2). Mandanten- und Löschfilter gelten für jede Abfrage. Listen
// sind begrenzt (Seite, höchstens 200 Ids je Aufruf); Inhalte von Dateien und Anhängen werden nur
// geladen, wo sie gebraucht werden.

/// <summary>Eine Seite einer Liste mit der Gesamtzahl.</summary>
public sealed record TabletPage<T>(IReadOnlyList<T> Items, int Total);

/// <summary>
/// Speichern des Moduls mitten in einem Befehl (5.2 Schritt 4 vor dem Schreiben der Datei, 5.5
/// Schritt 4). Am Ende eines Befehls speichert ohnehin der <c>UnitOfWorkBehavior</c>.
/// </summary>
public interface ITabletUnitOfWork : IUnitOfWork
{
}

/// <summary>
/// Sperre je Mandant und Name (5: je Mandant und Dienst höchstens ein Schritt zugleich). Wer sie nicht
/// bekommt, überspringt den Schritt.
/// </summary>
public interface ITabletStepLock
{
    /// <summary>Versucht die Sperre zu nehmen; <c>null</c>, wenn sie ein anderer hält. Freigabe mit <c>DisposeAsync</c>.</summary>
    Task<IAsyncDisposable?> TryAcquireAsync(string name, CancellationToken cancellationToken);
}

/// <summary>
/// Schlüssel in den Dateien (XR-15, XR-17). Neue Einträge werden verfolgt und mit dem nächsten
/// Speichern geschrieben (5.2 Schritt 4: in derselben Transaktion wie die Datei).
/// </summary>
public interface IExternalKeys
{
    /// <summary>
    /// Schlüssel einer Sache: der bestehende Eintrag, sonst ein neuer mit dem alten Schlüssel (wenn
    /// grösser 0) oder dem nächsten Wert des Zählers. Ohne eingerichteten Zähler und ohne alten
    /// Schlüssel: <see cref="InvalidOperationException"/> (<c>InitializeExternalKeys</c> fehlt, XR-16).
    /// </summary>
    Task<int> ResolveAsync(int kind, Guid entityId, int? legacyId, CancellationToken cancellationToken);

    /// <summary>Wie <see cref="ResolveAsync"/> für viele Sachen einer Art (höchstens 200 je Aufruf).</summary>
    Task<IReadOnlyDictionary<Guid, int>> ResolveManyAsync(int kind, IReadOnlyList<(Guid EntityId, int? LegacyId)> entities, CancellationToken cancellationToken);

    /// <summary>Die Sache zu einem Schlüssel aus <c>tablet.external_keys</c>; <c>null</c> ohne Eintrag (dann gilt <c>LegacyId</c>, XR-17).</summary>
    Task<Guid?> FindEntityAsync(int kind, int externalKey, CancellationToken cancellationToken);

    /// <summary>Wie <see cref="FindEntityAsync"/> für viele Schlüssel einer Art.</summary>
    Task<IReadOnlyDictionary<int, Guid>> FindEntitiesAsync(int kind, IReadOnlyList<int> externalKeys, CancellationToken cancellationToken);

    /// <summary>Stand der Zähler je Art; leer vor der Einführung.</summary>
    Task<IReadOnlyDictionary<int, int>> GetCountersAsync(CancellationToken cancellationToken);

    /// <summary>Legt einen Zähler an oder hebt ihn an (nie abwärts, XR-16).</summary>
    Task SetCounterAsync(int kind, int nextValue, CancellationToken cancellationToken);
}

/// <summary>Filter der Liste der Läufe (Maske, 8.4).</summary>
public sealed record TabletRunFilter(DateTime? From, DateTime? To, int? Kind);

/// <summary>Läufe (<c>tablet.runs</c>).</summary>
public interface ITabletRunRepository
{
    /// <summary>Nächste Lauf-Nr. aus <c>tablet.run_number_seq</c>.</summary>
    Task<int> NextRunNumberAsync(CancellationToken cancellationToken);

    /// <summary>Nimmt einen Lauf auf.</summary>
    Task AddAsync(TabletRun run, CancellationToken cancellationToken);

    /// <summary>Markiert einen Lauf als geändert.</summary>
    void Update(TabletRun run);

    /// <summary>Ein Lauf, verfolgt.</summary>
    Task<TabletRun?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Der Lauf des Zeitplans einer Art an einem Tag (5.1 Schritt 1).</summary>
    Task<TabletRun?> FindScheduledAsync(int kind, DateOnly businessDate, CancellationToken cancellationToken);

    /// <summary>Läufe in einem Zustand (z. B. 1 «läuft» nach einem Neustart).</summary>
    Task<IReadOnlyList<TabletRun>> ListByStateAsync(int state, CancellationToken cancellationToken);

    /// <summary>Lauf-Nr. zu Ids (Spalte «ID» des Dialogs «Transferstatus»).</summary>
    Task<IReadOnlyDictionary<Guid, int>> GetRunNumbersAsync(IReadOnlyList<Guid> runIds, CancellationToken cancellationToken);

    /// <summary>Seite der Läufe, jüngste zuerst, nur lesend.</summary>
    Task<TabletPage<TabletRun>> ListAsync(TabletRunFilter filter, int skip, int take, CancellationToken cancellationToken);
}

/// <summary>Hindatei ohne Inhalt (Listen der Maske).</summary>
public sealed record TabletOutboundFileSummary(
    Guid Id,
    Guid RunId,
    int FileKind,
    int FileNumber,
    string FileName,
    int SizeBytes,
    int ElementCount,
    bool IsDryRun,
    int State,
    DateTime? WrittenAt,
    DateTime? PickedUpAt,
    string? LastSeenName,
    string? ErrorText,
    DateTimeOffset CreatedAt);

/// <summary>Hindateien (<c>tablet.outbound_files</c>).</summary>
public interface ITabletOutboundFileRepository
{
    /// <summary>Nächste Datei-Nr. aus <c>tablet.file_number_seq</c> (XR-10).</summary>
    Task<int> NextFileNumberAsync(CancellationToken cancellationToken);

    /// <summary>Nimmt eine Datei auf.</summary>
    Task AddAsync(TabletOutboundFile file, CancellationToken cancellationToken);

    /// <summary>Markiert eine Datei als geändert.</summary>
    void Update(TabletOutboundFile file);

    /// <summary>Eine Datei mit Inhalt, verfolgt.</summary>
    Task<TabletOutboundFile?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Eine Datei nach Namen, verfolgt.</summary>
    Task<TabletOutboundFile?> FindByNameAsync(string fileName, CancellationToken cancellationToken);

    /// <summary>Dateien in den Zuständen (5.2 Wiederanlauf: 1; 5.4 Überwachung: 2 und 4), verfolgt, mit Inhalt.</summary>
    Task<IReadOnlyList<TabletOutboundFile>> ListByStateAsync(IReadOnlyList<int> states, CancellationToken cancellationToken);

    /// <summary>Namen aller Dateien, die noch im Ordner liegen können (Zustände 2 und 4, ohne Probelauf; 5.4 fremder Schreiber).</summary>
    Task<IReadOnlyList<string>> ListOpenFileNamesAsync(CancellationToken cancellationToken);

    /// <summary>Leert den Inhalt der vor <paramref name="writtenBefore"/> geschriebenen Dateien; Rückgabe: Zahl.</summary>
    Task<int> ClearContentAsync(DateTime writtenBefore, CancellationToken cancellationToken);

    /// <summary>Seite der Dateien ohne Inhalt, jüngste zuerst.</summary>
    Task<TabletPage<TabletOutboundFileSummary>> ListSummariesAsync(IReadOnlyList<int>? states, int skip, int take, CancellationToken cancellationToken);
}

/// <summary>Stand je Etappe (<c>tablet.task_transfers</c>).</summary>
public interface ITabletTaskTransferRepository
{
    /// <summary>Nimmt einen Stand auf.</summary>
    Task AddAsync(TabletTaskTransfer transfer, CancellationToken cancellationToken);

    /// <summary>Markiert einen Stand als geändert.</summary>
    void Update(TabletTaskTransfer transfer);

    /// <summary>Stand einer Etappe, verfolgt.</summary>
    Task<TabletTaskTransfer?> FindByTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Stand zu einer Kennung <c>ORDER_ID</c>, verfolgt.</summary>
    Task<TabletTaskTransfer?> FindByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken);

    /// <summary>Stände mehrerer Etappen (höchstens 200 Ids je Aufruf), verfolgt.</summary>
    Task<IReadOnlyList<TabletTaskTransfer>> ListByTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>Etappen mit erzeugter Datei, deren Status 5 aussteht (5.2 Wiederanlauf), verfolgt.</summary>
    Task<IReadOnlyList<TabletTaskTransfer>> ListPendingAsync(CancellationToken cancellationToken);
}

/// <summary>Ereignisse (<c>tablet.transfer_events</c>).</summary>
public interface ITabletEventRepository
{
    /// <summary>Nimmt ein Ereignis auf.</summary>
    Task AddAsync(TabletTransferEvent transferEvent, CancellationToken cancellationToken);

    /// <summary>Ereignisse einer Etappe, jüngste zuerst, höchstens <paramref name="take"/> (Dialog «Transferstatus»).</summary>
    Task<IReadOnlyList<TabletTransferEvent>> ListByTaskAsync(Guid taskId, int take, CancellationToken cancellationToken);

    /// <summary>Seite der Ereignisse eines Laufs, in der Reihenfolge des Geschehens.</summary>
    Task<TabletPage<TabletTransferEvent>> ListByRunAsync(Guid runId, int skip, int take, CancellationToken cancellationToken);
}

/// <summary>Rückdatei ohne Positionen und Infos (Listen der Maske).</summary>
public sealed record TabletInboundMessageSummary(
    Guid Id,
    Guid RunId,
    string FileName,
    string ExternalOrderId,
    Guid? TaskId,
    int State,
    int Attempts,
    DateTime ReceivedAt,
    DateTime? BookedAt,
    string? Warnings,
    string? LastError);

/// <summary>Rückdateien (<c>tablet.inbound_messages</c> mit Positionen und Infos).</summary>
public interface ITabletInboundRepository
{
    /// <summary>Nimmt eine Rückdatei auf.</summary>
    Task AddAsync(TabletInboundMessage message, CancellationToken cancellationToken);

    /// <summary>Markiert eine Rückdatei als geändert.</summary>
    void Update(TabletInboundMessage message);

    /// <summary>Eine Rückdatei mit Positionen und Infos, verfolgt.</summary>
    Task<TabletInboundMessage?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Rückdatei zum SHA-256 der Bytes (XR-21), ohne Positionen.</summary>
    Task<TabletInboundMessageSummary?> FindByHashAsync(string contentHash, CancellationToken cancellationToken);

    /// <summary>Rückdateien in den Zuständen (5.5: 1 und 4), verfolgt, mit Positionen und Infos; höchstens <paramref name="take"/>.</summary>
    Task<IReadOnlyList<TabletInboundMessage>> ListByStateAsync(IReadOnlyList<int> states, int take, CancellationToken cancellationToken);

    /// <summary>Rückdateien einer Etappe ohne Positionen, jüngste zuerst.</summary>
    Task<IReadOnlyList<TabletInboundMessageSummary>> ListByTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Rückdateien zu einer Kennung ohne Positionen, jüngste zuerst.</summary>
    Task<IReadOnlyList<TabletInboundMessageSummary>> ListByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken);

    /// <summary>Verbuchte Rückdateien einer Etappe (Zustände 2 und 3) ausser <paramref name="exceptId"/>, verfolgt (XR-21: «ersetzt»).</summary>
    Task<IReadOnlyList<TabletInboundMessage>> ListBookedByTaskAsync(Guid taskId, Guid exceptId, CancellationToken cancellationToken);

    /// <summary>Seite der Rückdateien ohne Positionen, jüngste zuerst.</summary>
    Task<TabletPage<TabletInboundMessageSummary>> ListSummariesAsync(IReadOnlyList<int>? states, int skip, int take, CancellationToken cancellationToken);
}

/// <summary>Anhang ohne Inhalt.</summary>
public sealed record TabletAttachmentSummary(Guid Id, Guid MessageId, Guid? TaskId, int Kind, string FileName, string MediaType, string Sha256, int SizeBytes, Guid? DocumentId);

/// <summary>Anhänge (<c>tablet.attachments</c>).</summary>
public interface ITabletAttachmentRepository
{
    /// <summary>Nimmt einen Anhang auf.</summary>
    Task AddAsync(TabletAttachment attachment, CancellationToken cancellationToken);

    /// <summary>Markiert einen Anhang als geändert.</summary>
    void Update(TabletAttachment attachment);

    /// <summary>Ein Anhang mit Inhalt, verfolgt.</summary>
    Task<TabletAttachment?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary><c>true</c>, wenn die Etappe diesen Anhang schon hat (eindeutig je Etappe, Art, SHA-256).</summary>
    Task<bool> ExistsAsync(Guid taskId, int kind, string sha256, CancellationToken cancellationToken);

    /// <summary>Anhänge einer Rückdatei ohne Inhalt.</summary>
    Task<IReadOnlyList<TabletAttachmentSummary>> ListByMessageAsync(Guid messageId, CancellationToken cancellationToken);

    /// <summary>Anhänge einer Etappe ohne Inhalt.</summary>
    Task<IReadOnlyList<TabletAttachmentSummary>> ListByTaskAsync(Guid taskId, CancellationToken cancellationToken);
}

/// <summary>Personalnummern, die XOR kennt (<c>tablet.known_employee_numbers</c>, XR-06).</summary>
public interface IKnownEmployeeNumbers
{
    /// <summary>Von den genannten Nummern jene, die XOR noch nicht aus einer Liste kennt.</summary>
    Task<IReadOnlyList<int>> FindUnknownAsync(IReadOnlyCollection<int> numbers, CancellationToken cancellationToken);

    /// <summary>Hält die Nummern einer geschriebenen Mitarbeiterliste fest (neu oder <c>LastSentAt</c>).</summary>
    Task MarkSentAsync(IReadOnlyCollection<int> numbers, DateTime sentAt, CancellationToken cancellationToken);
}
