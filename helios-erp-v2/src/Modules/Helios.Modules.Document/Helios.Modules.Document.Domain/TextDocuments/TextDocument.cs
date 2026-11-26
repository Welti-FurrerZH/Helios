using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.TextDocuments;

/// <summary>
/// Dokument: der Verweis auf eine Word-Vorlage (z. B. «Offerte Umzug deutsch»), aus der
/// Benutzer in Offerten, Aufträgen und Projektschritten ein Schriftstück erzeugen.
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTextDocument</c>. Das Dokument enthält keinen
/// Text: Es nennt nur die Datei. Der volle Pfad setzt sich aus dem Vorlagenpfad des Bereichs,
/// dem <see cref="PathPart"/> und dem <see cref="FileName"/> zusammen
/// (<c>usp_PROJ_GetStepInfo</c>).
/// </para>
/// <para>
/// Ein Dokument gehört zu genau einer Gruppe und wird nur über sie geändert
/// (<see cref="TextDocumentGroup"/>). Gelöschte Dokumente bleiben als Historie erhalten
/// (Altsystem: <c>dbStatus = 'D'</c>), weil Aufträge auf sie verweisen
/// (<c>tblOrderDocument.intTextDocumentID</c>).
/// </para>
/// </remarks>
public sealed class TextDocument : Entity<TextDocumentId>, IAuditable, ITenantScoped, IAuditStamp, ITenantStamp
{
    /// <summary>Höchstlänge der Beschreibung. Das Altsystem begrenzte sie nicht (<c>nvarchar(max)</c>).</summary>
    public const int DescriptionMaxLength = 200;

    /// <summary>Wie im Altsystem (<c>strPathPart nvarchar(255)</c>).</summary>
    public const int PathPartMaxLength = 255;

    /// <summary>Wie im Altsystem (<c>strFilename nvarchar(255)</c>).</summary>
    public const int FileNameMaxLength = 255;

    /// <summary>Wie im Altsystem (<c>strPath nvarchar(255)</c>).</summary>
    public const int SourceDirectoryMaxLength = 255;

    /// <summary>Höchstlänge der Papierschächte, wie beim Bereich. Das Altsystem begrenzte sie nicht.</summary>
    public const int TrayMaxLength = 255;

    internal TextDocument(TextDocumentId id, TextDocumentData data, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Change(data);
    }

    private TextDocument()
    {
    }

    /// <summary>Reihenfolge innerhalb der Gruppe (Feld «Sortierung»).</summary>
    public int SortOrder { get; private set; }

    /// <summary>
    /// Sprache der Vorlage (de, fr, it, en); <c>null</c>, wenn sie für alle Sprachen gilt
    /// (Altsystem: <c>intLanguageID = 0</c>).
    /// </summary>
    public string? Language { get; private set; }

    /// <summary>Beschreibung; unter ihr steht das Dokument zur Auswahl.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>
    /// Unterordner unter dem Vorlagenpfad des Bereichs mit <c>\</c> als Trennzeichen, ohne
    /// Trennzeichen am Rand; leer für den Vorlagenpfad selbst (Feld «Teilpfad»).
    /// </summary>
    public string PathPart { get; private set; } = string.Empty;

    /// <summary>Dateiname der Vorlage ohne Verzeichnis (Feld «Dateiname»).</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>
    /// Verzeichnis, in dem die Vorlage bei der Erfassung lag (Feld «Verzeichnis»). Nur zur
    /// Auskunft: Geöffnet wird die Vorlage über Vorlagenpfad, Teilpfad und Dateiname.
    /// </summary>
    public string SourceDirectory { get; private set; } = string.Empty;

    /// <summary>Papierschacht der ersten Seite beim Druck; leer für die Vorgabe des Bereichs.</summary>
    public string FirstPageTray { get; private set; } = string.Empty;

    /// <summary>Papierschacht der Folgeseiten beim Druck; leer für die Vorgabe des Bereichs.</summary>
    public string OtherPagesTray { get; private set; } = string.Empty;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTextDocument.intTextDocumentID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile für die Erkennung gleichzeitiger Änderungen (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>Mandant; derselbe wie der Mandant der Gruppe.</summary>
    public Guid TenantId { get; private set; }

    // Jedes Dokument trägt wie im Altsystem eigene Audit-Angaben.
    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>
    /// Teilpfad und Dateiname als ein Pfad relativ zum Vorlagenpfad des Bereichs, z. B.
    /// <c>Zürich\Offerte.dot</c>.
    /// </summary>
    public string RelativePath => PathPart.Length == 0 ? FileName : PathPart + "\\" + FileName;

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

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId)
    {
        TenantId = tenantId;
    }

    internal void Change(TextDocumentData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt das Dokument unberührt.
        var sortOrder = TextDocumentInput.SortOrder(data.SortOrder);
        var language = TextDocumentInput.Language(data.Language);
        var description = TextDocumentInput.Required(
            data.Description,
            DescriptionMaxLength,
            TextDocumentGroup.DescriptionRequiredRule,
            TextDocumentGroup.DescriptionTooLongRule,
            "Die Beschreibung");
        var pathPart = TextDocumentInput.PathPart(data.PathPart);
        var fileName = TextDocumentInput.FileName(data.FileName);
        var sourceDirectory = TextDocumentInput.Optional(
            data.SourceDirectory,
            SourceDirectoryMaxLength,
            TextDocumentGroup.SourceDirectoryTooLongRule,
            "Das Verzeichnis");
        var firstPageTray = TextDocumentInput.Optional(
            data.FirstPageTray,
            TrayMaxLength,
            TextDocumentGroup.TrayTooLongRule,
            "Der Schacht der ersten Seite");
        var otherPagesTray = TextDocumentInput.Optional(
            data.OtherPagesTray,
            TrayMaxLength,
            TextDocumentGroup.TrayTooLongRule,
            "Der Schacht der Folgeseiten");

        SortOrder = sortOrder;
        Language = language;
        Description = description;
        PathPart = pathPart;
        FileName = fileName;
        SourceDirectory = sourceDirectory;
        FirstPageTray = firstPageTray;
        OtherPagesTray = otherPagesTray;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }
}
