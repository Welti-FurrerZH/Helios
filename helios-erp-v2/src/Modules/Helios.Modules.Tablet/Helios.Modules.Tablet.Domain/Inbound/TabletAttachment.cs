using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Inbound;

/// <summary>Art eines Anhangs (Spalte <c>attachments.kind</c>).</summary>
public static class TabletAttachmentKinds
{
    /// <summary>Unterschrift.</summary>
    public const int Signature = 1;

    /// <summary>Zweite Unterschrift.</summary>
    public const int Signature2 = 2;

    /// <summary>Dokument (PDF, Bild, Video aus <c>INFO</c> 5).</summary>
    public const int Document = 3;

    /// <summary><c>true</c> für eine bekannte Art.</summary>
    public static bool IsValid(int kind) => kind is Signature or Signature2 or Document;
}

/// <summary>
/// Ein Anhang einer Rückdatei (Tabelle <c>tablet.attachments</c>, Entwurf 3.2): Unterschriften und die
/// von XOR gelieferten PDF und Bilder. Eindeutig je (Etappe, Art, SHA-256): Ein Anhang, der mit einer
/// wiederholten Rückdatei erneut kommt, entsteht nicht doppelt. Abrufbar nur über die Etappe mit
/// <c>order.feedback.view</c> (5.6); Paket X6 legt sie später als Dokument ab (<see cref="DocumentId"/>).
/// </summary>
public sealed class TabletAttachment : AuditableEntity<Guid>
{
    /// <summary>Höchstlänge des Dateinamens.</summary>
    public const int FileNameMaxLength = 200;

    /// <summary>Höchstlänge des Medientyps.</summary>
    public const int MediaTypeMaxLength = 80;

    private TabletAttachment(Guid id, Guid messageId, Guid? taskId, int kind, string fileName, string mediaType, byte[] content)
        : base(id)
    {
        MessageId = messageId;
        TaskId = taskId;
        Kind = kind;
        FileName = fileName;
        MediaType = mediaType;
        Content = content;
        Sha256 = TabletOutboundFile.Sha256(content);
        SizeBytes = content.Length;
    }

    private TabletAttachment()
    {
        FileName = string.Empty;
        MediaType = string.Empty;
        Content = [];
        Sha256 = string.Empty;
    }

    /// <summary>Die Rückdatei.</summary>
    public Guid MessageId { get; private set; }

    /// <summary>Die Etappe; leer, solange sie nicht gefunden ist.</summary>
    public Guid? TaskId { get; private set; }

    /// <summary>Art (<see cref="TabletAttachmentKinds"/>).</summary>
    public int Kind { get; private set; }

    /// <summary>Dateiname ohne Pfad (<see cref="Format.TabletFileNames.SafeAttachmentName"/>).</summary>
    public string FileName { get; private set; }

    /// <summary>Medientyp, z. B. <c>application/pdf</c>.</summary>
    public string MediaType { get; private set; }

    /// <summary>Die Bytes.</summary>
    public byte[] Content { get; private set; }

    /// <summary>SHA-256 der Bytes.</summary>
    public string Sha256 { get; private set; }

    /// <summary>Grösse in Bytes.</summary>
    public int SizeBytes { get; private set; }

    /// <summary>Dokument in der allgemeinen Ablage, sobald angeschlossen (6.4).</summary>
    public Guid? DocumentId { get; private set; }

    /// <summary>Legt einen Anhang an.</summary>
    public static TabletAttachment Create(Guid id, Guid messageId, Guid? taskId, int kind, string fileName, string mediaType, byte[] content)
    {
        if (id == Guid.Empty || messageId == Guid.Empty)
        {
            throw new ArgumentException("Id und Rückdatei des Anhangs sind Pflicht.", nameof(id));
        }

        if (!TabletAttachmentKinds.IsValid(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art des Anhangs.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaType);
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length == 0)
        {
            throw new ArgumentException("Ein Anhang ohne Inhalt wird nicht gespeichert.", nameof(content));
        }

        var name = fileName.Trim();
        var type = mediaType.Trim();
        return new TabletAttachment(
            id,
            messageId,
            taskId,
            kind,
            name.Length <= FileNameMaxLength ? name : name[..FileNameMaxLength],
            type.Length <= MediaTypeMaxLength ? type : type[..MediaTypeMaxLength],
            content);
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

    /// <summary>Der Anhang liegt in der allgemeinen Dokumentablage.</summary>
    public void LinkDocument(Guid documentId)
    {
        if (documentId == Guid.Empty)
        {
            throw new ArgumentException("Das Dokument fehlt.", nameof(documentId));
        }

        DocumentId = documentId;
    }
}
