using System.Security.Cryptography;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Outbound;

/// <summary>
/// Eine Hindatei (Tabelle <c>tablet.outbound_files</c>, Entwurf 3.2). Der Inhalt wird mitgespeichert,
/// damit ein Wiederanlauf dieselbe Datei schreibt (5.2 Schritt 5), und nach <c>KeepContentDays</c>
/// geleert; der SHA-256 bleibt. Zustände nach <see cref="TabletOutboundFileStates"/>.
/// </summary>
public sealed class TabletOutboundFile : AuditableEntity<Guid>
{
    /// <summary>Höchstlänge des Dateinamens.</summary>
    public const int FileNameMaxLength = 120;

    /// <summary>Höchstlänge der zuletzt gesehenen Namensform.</summary>
    public const int LastSeenNameMaxLength = 160;

    /// <summary>Höchstlänge des Fehlertexts (ohne Inhalte der Datei).</summary>
    public const int ErrorTextMaxLength = 1000;

    private TabletOutboundFile(Guid id, Guid runId, int fileKind, int fileNumber, string fileName, byte[] content, int elementCount, bool isDryRun)
        : base(id)
    {
        RunId = runId;
        FileKind = fileKind;
        FileNumber = fileNumber;
        FileName = fileName;
        Content = content;
        ContentHash = Sha256(content);
        SizeBytes = content.Length;
        ElementCount = elementCount;
        IsDryRun = isDryRun;
        State = TabletOutboundFileStates.Created;
    }

    private TabletOutboundFile()
    {
        FileName = string.Empty;
        ContentHash = string.Empty;
    }

    /// <summary>Der Lauf, der die Datei erzeugt hat.</summary>
    public Guid RunId { get; private set; }

    /// <summary>Art (<see cref="TabletFileKinds"/>).</summary>
    public int FileKind { get; private set; }

    /// <summary>Zweite Zahl im Dateinamen (<c>tablet.file_number_seq</c>); eindeutig.</summary>
    public int FileNumber { get; private set; }

    /// <summary>Dateiname (<see cref="TabletFileNames.Build"/>); eindeutig.</summary>
    public string FileName { get; private set; }

    /// <summary>Die geschriebenen Bytes; nach <c>KeepContentDays</c> leer.</summary>
    public byte[]? Content { get; private set; }

    /// <summary>SHA-256 der Bytes (64 Zeichen, Kleinbuchstaben).</summary>
    public string ContentHash { get; private set; }

    /// <summary>Grösse in Bytes.</summary>
    public int SizeBytes { get; private set; }

    /// <summary>Zahl der <c>ORDER</c> / <c>USER</c> / <c>VEHICLE</c> / <c>Artikelstamm</c>.</summary>
    public int ElementCount { get; private set; }

    /// <summary>
    /// <c>true</c>, wenn die Datei in den Probeordner geht (<c>DryRun</c>, 7.2). Sie wird nie abgeholt;
    /// die Überwachung (5.4) lässt sie aus.
    /// </summary>
    public bool IsDryRun { get; private set; }

    /// <summary>Zustand (<see cref="TabletOutboundFileStates"/>).</summary>
    public int State { get; private set; }

    /// <summary>Zeitpunkt, zu dem die Datei als <c>*.xml</c> im Ordner lag (UTC).</summary>
    public DateTime? WrittenAt { get; private set; }

    /// <summary>Zeitpunkt, zu dem keine Namensform mehr im Ordner lag (UTC).</summary>
    public DateTime? PickedUpAt { get; private set; }

    /// <summary>Zuletzt gesehene Namensform (z. B. <c>…retry.xml</c>).</summary>
    public string? LastSeenName { get; private set; }

    /// <summary>Fehlertext ohne Inhalte der Datei.</summary>
    public string? ErrorText { get; private set; }

    /// <summary>Legt eine erzeugte Datei an (Zustand 1, 5.2 Schritt 4).</summary>
    public static TabletOutboundFile Create(Guid id, Guid runId, int fileKind, int fileNumber, string fileName, byte[] content, int elementCount, bool isDryRun)
    {
        if (id == Guid.Empty || runId == Guid.Empty)
        {
            throw new ArgumentException("Id und Lauf der Datei sind Pflicht.", nameof(id));
        }

        if (!TabletFileKinds.IsValid(fileKind))
        {
            throw new ArgumentOutOfRangeException(nameof(fileKind), fileKind, "Unbekannte Art der Hindatei.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(fileNumber, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (fileName.Length > FileNameMaxLength)
        {
            throw new ArgumentException("Der Dateiname ist zu lang.", nameof(fileName));
        }

        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfNegative(elementCount);
        return new TabletOutboundFile(id, runId, fileKind, fileNumber, fileName, content, elementCount, isDryRun);
    }

    /// <summary>SHA-256 in Kleinbuchstaben.</summary>
    public static string Sha256(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Die Datei liegt als <c>*.xml</c> im Ordner (Zustand 2, XR-12).</summary>
    public void MarkWritten(DateTime writtenAt)
    {
        if (State is not (TabletOutboundFileStates.Created or TabletOutboundFileStates.Failed))
        {
            return;
        }

        State = TabletOutboundFileStates.Written;
        WrittenAt = TabletClock.Utc(writtenAt);
        ErrorText = null;
    }

    /// <summary>Keine Namensform liegt mehr im Ordner (Zustand 3).</summary>
    /// <returns><c>true</c>, wenn sich der Zustand geändert hat (Ereignis 3).</returns>
    public bool MarkPickedUp(DateTime pickedUpAt)
    {
        if (State is not (TabletOutboundFileStates.Written or TabletOutboundFileStates.Stuck))
        {
            return false;
        }

        State = TabletOutboundFileStates.PickedUp;
        PickedUpAt = TabletClock.Utc(pickedUpAt);
        return true;
    }

    /// <summary>Die Datei hängt (Zustand 4).</summary>
    /// <returns><c>true</c> beim ersten Mal (Ereignis 4 nur einmal).</returns>
    public bool MarkStuck(string? lastSeenName)
    {
        LastSeenName = Clip(lastSeenName, LastSeenNameMaxLength);
        if (State != TabletOutboundFileStates.Written)
        {
            return false;
        }

        State = TabletOutboundFileStates.Stuck;
        return true;
    }

    /// <summary>Merkt die zuletzt gesehene Namensform, ohne den Zustand zu ändern.</summary>
    public void SeeName(string? name) => LastSeenName = Clip(name, LastSeenNameMaxLength);

    /// <summary>Ein Benutzer hat die Datei zurückgezogen (Zustand 5).</summary>
    public void MarkWithdrawn()
    {
        if (State is TabletOutboundFileStates.PickedUp)
        {
            throw new InvalidOperationException("Eine abgeholte Datei kann nicht zurückgezogen werden.");
        }

        State = TabletOutboundFileStates.Withdrawn;
    }

    /// <summary>Das Schreiben ist gescheitert (Zustand 6); der Text enthält keine Inhalte der Datei.</summary>
    public void MarkFailed(string errorText)
    {
        if (State is not (TabletOutboundFileStates.Created or TabletOutboundFileStates.Failed))
        {
            return;
        }

        State = TabletOutboundFileStates.Failed;
        ErrorText = Clip(errorText, ErrorTextMaxLength);
    }

    /// <summary>Leert den gespeicherten Inhalt (nach <c>KeepContentDays</c>); Hash und Grösse bleiben.</summary>
    public void ClearContent() => Content = null;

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
