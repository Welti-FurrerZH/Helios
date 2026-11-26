using Helios.Modules.Tablet.Domain.Format;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Inbound;

/// <summary>Zustand einer Rückdatei (Spalte <c>inbound_messages.state</c>).</summary>
public static class TabletInboundStates
{
    /// <summary>Gelesen, noch nicht verbucht.</summary>
    public const int Read = 1;

    /// <summary>Verbucht.</summary>
    public const int Booked = 2;

    /// <summary>Verbucht mit Warnungen.</summary>
    public const int BookedWithWarnings = 3;

    /// <summary>Fehler (wiederholbar).</summary>
    public const int Failed = 4;

    /// <summary>Duplikat.</summary>
    public const int Duplicate = 5;

    /// <summary>Ersetzt: eine jüngere Rückdatei derselben Etappe gilt (XR-21).</summary>
    public const int Replaced = 6;

    /// <summary><c>true</c> für einen bekannten Zustand.</summary>
    public static bool IsValid(int state) => state is >= Read and <= Replaced;
}

/// <summary>Zustand einer Position der Rückdatei (Spalte <c>inbound_positions.state</c>).</summary>
public static class TabletInboundPositionStates
{
    /// <summary>Neu.</summary>
    public const int New = 1;

    /// <summary>Verbucht.</summary>
    public const int Booked = 2;

    /// <summary>Übersprungen (mit Warnung).</summary>
    public const int Skipped = 3;

    /// <summary>Fehler.</summary>
    public const int Failed = 4;

    /// <summary><c>true</c> für einen bekannten Zustand.</summary>
    public static bool IsValid(int state) => state is >= New and <= Failed;
}

/// <summary>
/// Eine Rückdatei (Tabelle <c>tablet.inbound_messages</c>, Entwurf 3.2; Vorbild
/// <c>xst_trtMOExportOrder</c>) mit ihren Positionen und Infos. Der SHA-256 der Dateibytes ist
/// eindeutig: Dieselbe Datei wird nie zweimal verbucht (XR-21). Anhänge und Unterschriften liegen in
/// <see cref="TabletAttachment"/>, nie in einer Info.
/// </summary>
public sealed class TabletInboundMessage : AuditableEntity<Guid>
{
    /// <summary>Höchstlänge des Dateinamens.</summary>
    public const int FileNameMaxLength = 160;

    /// <summary>Höchstlänge eines Unterzeichners.</summary>
    public const int SignerMaxLength = 200;

    /// <summary>Höchstlänge der Warnungen (Regelnamen, durch Komma getrennt).</summary>
    public const int WarningsMaxLength = 2000;

    /// <summary>Höchstlänge des Fehlertexts.</summary>
    public const int ErrorMaxLength = 1000;

    private readonly List<TabletInboundPosition> _positions = [];
    private readonly List<TabletInboundInfo> _infos = [];

    private TabletInboundMessage(Guid id, Guid runId, string fileName, string contentHash, string externalOrderId, DateTime receivedAt)
        : base(id)
    {
        RunId = runId;
        FileName = fileName;
        ContentHash = contentHash;
        ExternalOrderId = externalOrderId;
        ReceivedAt = receivedAt;
        State = TabletInboundStates.Read;
    }

    private TabletInboundMessage()
    {
        FileName = string.Empty;
        ContentHash = string.Empty;
        ExternalOrderId = string.Empty;
    }

    /// <summary>Der Lauf, der die Datei eingelesen hat.</summary>
    public Guid RunId { get; private set; }

    /// <summary>Dateiname im Ordner «XOR2Dispo».</summary>
    public string FileName { get; private set; }

    /// <summary>SHA-256 der Dateibytes; eindeutig.</summary>
    public string ContentHash { get; private set; }

    /// <summary><c>comp_id</c> der Wurzel.</summary>
    public long CompanyId { get; private set; }

    /// <summary>Kennung <c>ORDER_ID</c>.</summary>
    public string ExternalOrderId { get; private set; }

    /// <summary>Die Etappe; leer, solange sie nicht gefunden ist (XR-33).</summary>
    public Guid? TaskId { get; private set; }

    /// <summary>Zustand (<see cref="TabletInboundStates"/>).</summary>
    public int State { get; private set; }

    /// <summary>Zahl der gescheiterten Versuche (5.5).</summary>
    public int Attempts { get; private set; }

    /// <summary>Eingang (UTC).</summary>
    public DateTime ReceivedAt { get; private set; }

    /// <summary>Verbuchung (UTC).</summary>
    public DateTime? BookedAt { get; private set; }

    /// <summary>Name des Unterzeichners.</summary>
    public string? SignerName { get; private set; }

    /// <summary>Name des zweiten Unterzeichners.</summary>
    public string? Signer2Name { get; private set; }

    /// <summary>Arbeitsbeginn (<c>FREE1</c> des <c>ORDER</c>).</summary>
    public TimeOnly? WorkStart { get; private set; }

    /// <summary>Arbeitsende (<c>FREE2</c> des <c>ORDER</c>).</summary>
    public TimeOnly? WorkEnd { get; private set; }

    /// <summary>Risikoanalyse ja/nein; leer, wenn nicht geliefert.</summary>
    public bool? RiskAnalysis { get; private set; }

    /// <summary>Regelnamen der Warnungen, durch Komma getrennt; keine Inhalte.</summary>
    public string? Warnings { get; private set; }

    /// <summary>Letzter Fehler ohne Inhalte der Datei.</summary>
    public string? LastError { get; private set; }

    /// <summary>Die Positionen in der Reihenfolge der Datei.</summary>
    public IReadOnlyList<TabletInboundPosition> Positions => _positions;

    /// <summary>Die Infos in der Reihenfolge der Datei (ohne Dateiinhalte).</summary>
    public IReadOnlyList<TabletInboundInfo> Infos => _infos;

    /// <summary>
    /// Nimmt eine gelesene Rückdatei auf (5.5 Schritt 4): Kopf, Positionen und Infos. Anhänge legt der
    /// Aufrufer als <see cref="TabletAttachment"/> an und verknüpft sie über <see cref="LinkAttachment"/>.
    /// </summary>
    public static TabletInboundMessage Receive(Guid id, Guid runId, string fileName, string contentHash, TabletReturn content, DateTime receivedAt)
    {
        if (id == Guid.Empty || runId == Guid.Empty)
        {
            throw new ArgumentException("Id und Lauf der Rückdatei sind Pflicht.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentHash);
        ArgumentNullException.ThrowIfNull(content);

        var name = fileName.Trim();
        var message = new TabletInboundMessage(
            id,
            runId,
            name.Length <= FileNameMaxLength ? name : name[..FileNameMaxLength],
            contentHash,
            content.OrderId,
            TabletClock.Utc(receivedAt))
        {
            CompanyId = content.CompanyId,
            SignerName = Clip(content.Signer, SignerMaxLength),
            Signer2Name = Clip(content.Signer2, SignerMaxLength),
            WorkStart = content.WorkStart,
            WorkEnd = content.WorkEnd,
            RiskAnalysis = content.RiskAnalysis,
        };

        var sequence = 0;
        foreach (var position in content.Positions)
        {
            sequence++;
            message._positions.Add(TabletInboundPosition.Create(Guid.CreateVersion7(), sequence, position));
        }

        sequence = 0;
        foreach (var info in content.Infos)
        {
            sequence++;
            message._infos.Add(TabletInboundInfo.Create(Guid.CreateVersion7(), sequence, info));
        }

        message.SetWarnings(content.Warnings.Concat(content.Positions.SelectMany(position => position.Warnings)));
        return message;
    }

    /// <summary>Die Etappe ist gefunden.</summary>
    public void AssignTask(Guid taskId)
    {
        if (taskId == Guid.Empty)
        {
            throw new ArgumentException("Die Etappe fehlt.", nameof(taskId));
        }

        TaskId = taskId;
    }

    /// <summary>Verknüpft eine Info mit ihrem Anhang (XR-30).</summary>
    public void LinkAttachment(int infoSequence, Guid attachmentId)
    {
        var info = _infos.FirstOrDefault(candidate => candidate.Sequence == infoSequence)
            ?? throw new ArgumentOutOfRangeException(nameof(infoSequence), infoSequence, "Die Info gibt es nicht.");
        info.LinkAttachment(attachmentId);
    }

    /// <summary>Setzt den Zustand einer Position nach der Verbuchung.</summary>
    public void SetPositionState(int sequence, int state, string? note)
    {
        var position = _positions.FirstOrDefault(candidate => candidate.Sequence == sequence)
            ?? throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Die Position gibt es nicht.");
        position.SetState(state, note);
    }

    /// <summary>Verbucht (Zustand 2, mit Warnungen 3).</summary>
    public void MarkBooked(DateTime bookedAt, IEnumerable<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);
        SetWarnings((Warnings is null ? [] : Warnings.Split(',')).Concat(warnings));
        State = string.IsNullOrEmpty(Warnings) ? TabletInboundStates.Booked : TabletInboundStates.BookedWithWarnings;
        BookedAt = TabletClock.Utc(bookedAt);
        LastError = null;
    }

    /// <summary>Ein Versuch ist gescheitert (Zustand 4, <see cref="Attempts"/> plus 1).</summary>
    public void MarkFailed(string error)
    {
        Attempts++;
        State = TabletInboundStates.Failed;
        LastError = Clip(error, ErrorMaxLength);
    }

    /// <summary>Eine jüngere Rückdatei derselben Etappe gilt (Zustand 6, XR-21).</summary>
    public void MarkReplaced() => State = TabletInboundStates.Replaced;

    /// <summary>Duplikat (Zustand 5).</summary>
    public void MarkDuplicate() => State = TabletInboundStates.Duplicate;

    /// <summary><c>true</c>, wenn die Verbuchung wiederholt werden darf.</summary>
    public bool CanRetry => State is TabletInboundStates.Read or TabletInboundStates.Failed;

    private void SetWarnings(IEnumerable<string> warnings)
    {
        var text = string.Join(',', warnings.Where(rule => !string.IsNullOrWhiteSpace(rule)).Select(rule => rule.Trim()).Distinct(StringComparer.Ordinal));
        Warnings = text.Length == 0 ? null : text.Length <= WarningsMaxLength ? text : text[..WarningsMaxLength];
    }

    private static string? Clip(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim();
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

/// <summary>
/// Eine Position der Rückdatei (Tabelle <c>tablet.inbound_positions</c>; Vorbild
/// <c>xst_trtMOExportPosition</c>). Gehört zur Rückdatei.
/// </summary>
public sealed class TabletInboundPosition : Entity<Guid>
{
    /// <summary>Höchstlänge von <c>ITEM_ID</c> und <c>DESCRIPTION2</c>.</summary>
    public const int KeyMaxLength = 60;

    /// <summary>Höchstlänge der Notiz (Regelname).</summary>
    public const int NoteMaxLength = 300;

    private TabletInboundPosition(Guid id, int sequence, TabletReturnPosition position)
        : base(id)
    {
        Sequence = sequence;
        PositionType = position.PositionType;
        PosId = position.PosId;
        ItemKey = Clip(position.ItemId, KeyMaxLength);
        ResourceKey = Clip(position.Description2, KeyMaxLength);
        Quantity = position.Quantity;
        BreakHours = position.BreakHours;
        TimeFrom = position.TimeFrom;
        TimeTo = position.TimeTo;
        State = TabletInboundPositionStates.New;
    }

    private TabletInboundPosition()
    {
        ItemKey = string.Empty;
        ResourceKey = string.Empty;
    }

    /// <summary>Laufende Nummer in der Datei ab 1.</summary>
    public int Sequence { get; private set; }

    /// <summary><c>POSTYPE_ID</c>.</summary>
    public int PositionType { get; private set; }

    /// <summary><c>POS_ID</c>.</summary>
    public int? PosId { get; private set; }

    /// <summary><c>ITEM_ID</c>.</summary>
    public string ItemKey { get; private set; }

    /// <summary><c>DESCRIPTION2</c>.</summary>
    public string ResourceKey { get; private set; }

    /// <summary><c>QUANTITY_REAL</c>.</summary>
    public decimal Quantity { get; private set; }

    /// <summary><c>QUANTITY_GET</c>.</summary>
    public decimal? BreakHours { get; private set; }

    /// <summary><c>FREE1</c>.</summary>
    public TimeOnly? TimeFrom { get; private set; }

    /// <summary><c>FREE2</c>.</summary>
    public TimeOnly? TimeTo { get; private set; }

    /// <summary>Zustand (<see cref="TabletInboundPositionStates"/>).</summary>
    public int State { get; private set; }

    /// <summary>Regelname des Zustands; keine Inhalte.</summary>
    public string? Note { get; private set; }

    internal static TabletInboundPosition Create(Guid id, int sequence, TabletReturnPosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return new TabletInboundPosition(id, sequence, position);
    }

    internal void SetState(int state, string? note)
    {
        if (!TabletInboundPositionStates.IsValid(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "Unbekannter Zustand der Position.");
        }

        State = state;
        Note = string.IsNullOrWhiteSpace(note) ? null : Clip(note, NoteMaxLength);
    }

    private static string Clip(string? text, int maxLength)
    {
        var value = text?.Trim() ?? string.Empty;
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

/// <summary>
/// Eine Info der Rückdatei (Tabelle <c>tablet.inbound_infos</c>; Vorbild <c>xst_trtMOExportInfo</c>).
/// Ein Anhang steht nie in <see cref="Answer"/>, sondern über <see cref="AttachmentId"/>.
/// </summary>
public sealed class TabletInboundInfo : Entity<Guid>
{
    private TabletInboundInfo(Guid id, int sequence, int infoType, string question, string? answer, int? employeeNumber)
        : base(id)
    {
        Sequence = sequence;
        InfoType = infoType;
        Question = question;
        Answer = answer;
        EmployeeNumber = employeeNumber;
    }

    private TabletInboundInfo()
    {
        Question = string.Empty;
    }

    /// <summary>Laufende Nummer in der Datei ab 1.</summary>
    public int Sequence { get; private set; }

    /// <summary><c>INFOTYPE_ID</c>.</summary>
    public int InfoType { get; private set; }

    /// <summary><c>DESCRIPTION1</c>: Frage, Text oder Dateiname.</summary>
    public string Question { get; private set; }

    /// <summary><c>DESCRIPTION2</c> als Text; leer bei einem Anhang.</summary>
    public string? Answer { get; private set; }

    /// <summary>Personalnummer bei Bemerkungen (5) und Notizen (6).</summary>
    public int? EmployeeNumber { get; private set; }

    /// <summary>Der Anhang dieser Info.</summary>
    public Guid? AttachmentId { get; private set; }

    internal static TabletInboundInfo Create(Guid id, int sequence, TabletReturnInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        int? employeeNumber = null;
        if (info.File is null
            && info.InfoType is 5 or 6
            && int.TryParse(info.Text?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
            && number > 0)
        {
            employeeNumber = number;
        }

        return new TabletInboundInfo(id, sequence, info.InfoType, info.Description1, info.File is null ? info.Text : null, employeeNumber);
    }

    internal void LinkAttachment(Guid attachmentId)
    {
        if (attachmentId == Guid.Empty)
        {
            throw new ArgumentException("Der Anhang fehlt.", nameof(attachmentId));
        }

        AttachmentId = attachmentId;
    }
}
