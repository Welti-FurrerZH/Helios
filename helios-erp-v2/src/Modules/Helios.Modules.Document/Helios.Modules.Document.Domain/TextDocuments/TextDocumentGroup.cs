using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.TextDocuments;

/// <summary>
/// Gruppe von Dokumenten mit ihren Dokumenten, z. B. «Offerten» mit den Word-Vorlagen
/// «Offerte Umzug deutsch» und «Offerte Umzug französisch».
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTextDocumentGroup</c> mit den Zeilen aus
/// <c>tblTextDocument</c>, die auf sie zeigen. Die Maske «Dokumente» lädt und speichert beide
/// Tabellen gemeinsam; hier sind es ein Aggregat und seine Kind-Entitäten.
/// </para>
/// <para>
/// Eine Gruppe gehört zu einem Bereich oder gilt für alle Bereiche (<see cref="DepartmentId"/>
/// leer). Der Bereich gehört zum Modul Systemverwaltung und wird hier nur als Id geführt. Er
/// liefert den Vorlagenpfad, unter dem die Dateien der Dokumente liegen.
/// </para>
/// <para>
/// Der Name der Gruppe ist im Altsystem ein einfacher Text (<c>strDescription</c>), kein
/// Textschlüssel je Sprache; die Sprache steht am einzelnen Dokument.
/// </para>
/// </remarks>
public sealed class TextDocumentGroup : AuditableEntity<TextDocumentGroupId>
{
    /// <summary>Höchstlänge des Namens. Das Altsystem begrenzte ihn nicht (<c>nvarchar(max)</c>).</summary>
    public const int NameMaxLength = 200;

    /// <summary>Grösster Wert des Feldes «Sortierung» von Gruppen und Dokumenten.</summary>
    public const int SortOrderMax = 999_999;

    public const string GroupNameRequiredRule = "document.textdocument.group_name_required";
    public const string GroupNameTooLongRule = "document.textdocument.group_name_too_long";
    public const string DepartmentInvalidRule = "document.textdocument.department_invalid";
    public const string SortOrderInvalidRule = "document.textdocument.sort_order_invalid";
    public const string LanguageInvalidRule = "document.textdocument.language_invalid";
    public const string DescriptionRequiredRule = "document.textdocument.description_required";
    public const string DescriptionTooLongRule = "document.textdocument.description_too_long";
    public const string FileNameRequiredRule = "document.textdocument.file_name_required";
    public const string FileNameTooLongRule = "document.textdocument.file_name_too_long";
    public const string FileNameInvalidRule = "document.textdocument.file_name_invalid";
    public const string PathPartTooLongRule = "document.textdocument.path_part_too_long";
    public const string PathPartInvalidRule = "document.textdocument.path_part_invalid";
    public const string SourceDirectoryTooLongRule = "document.textdocument.source_directory_too_long";
    public const string TrayTooLongRule = "document.textdocument.tray_too_long";
    public const string ControlCharacterRule = "document.textdocument.control_character";
    public const string DocumentDuplicateRule = "document.textdocument.document_duplicate";
    public const string DocumentNotFoundRule = "document.textdocument.document_not_found";

    private readonly List<TextDocument> _documents = [];

    private TextDocumentGroup(TextDocumentGroupId id)
        : base(id)
    {
    }

    private TextDocumentGroup()
    {
    }

    /// <summary>
    /// Bereich, zu dem die Gruppe gehört (Id aus dem Modul Systemverwaltung); leer, wenn die
    /// Gruppe für alle Bereiche gilt.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Reihenfolge der Gruppe (Feld «Sortierung»).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Name der Gruppe (Feld «Name»).</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>tblTextDocumentGroup.intTextDocGroupID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Dokumente einschliesslich der gelöschten.</summary>
    public IReadOnlyCollection<TextDocument> Documents => _documents.AsReadOnly();

    /// <summary>Die nicht gelöschten Dokumente.</summary>
    public IEnumerable<TextDocument> ActiveDocuments => _documents.Where(document => !document.IsDeleted);

    public static TextDocumentGroup Create(
        TextDocumentGroupId id,
        Guid? departmentId,
        int sortOrder,
        string? name,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Gruppe darf nicht leer sein.", nameof(id));
        }

        var group = new TextDocumentGroup(id) { LegacyId = legacyId };
        group.Change(departmentId, sortOrder, name);
        return group;
    }

    /// <summary>Ändert Bereich, Sortierung und Namen der Gruppe. Die Dokumente bleiben unberührt.</summary>
    public void Change(Guid? departmentId, int sortOrder, string? name)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Gruppe unberührt.
        if (departmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                DepartmentInvalidRule,
                "Der Bereich ist ungültig. Für alle Bereiche bleibt das Feld leer.");
        }

        var checkedSortOrder = TextDocumentInput.SortOrder(sortOrder);
        var checkedName = TextDocumentInput.Required(
            name,
            NameMaxLength,
            GroupNameRequiredRule,
            GroupNameTooLongRule,
            "Der Name der Gruppe");

        DepartmentId = departmentId;
        SortOrder = checkedSortOrder;
        Name = checkedName;
    }

    /// <summary>Fügt der Gruppe ein Dokument hinzu.</summary>
    public TextDocument AddDocument(TextDocumentId id, TextDocumentData data, int? legacyId = null)
    {
        EnsureNewDocumentId(id);

        var document = new TextDocument(id, data, legacyId);
        Attach(document);
        return document;
    }

    /// <summary>Nur für die Datenübernahme: fügt ein Dokument hinzu, das im Altsystem bereits gelöscht ist.</summary>
    public TextDocument AddRemovedDocument(
        TextDocumentId id,
        TextDocumentData data,
        int? legacyId,
        DateTimeOffset removedAt,
        string removedBy)
    {
        EnsureNewDocumentId(id);

        var document = new TextDocument(id, data, legacyId);
        document.MarkDeleted(removedAt, removedBy);
        Attach(document);
        return document;
    }

    /// <summary>Ändert die Angaben eines nicht gelöschten Dokuments.</summary>
    public void ChangeDocument(TextDocumentId documentId, TextDocumentData data)
    {
        FindActiveDocument(documentId).Change(data);
    }

    /// <summary>Löscht ein Dokument. Es bleibt als Historie erhalten und steht nicht mehr zur Auswahl.</summary>
    public void RemoveDocument(TextDocumentId documentId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveDocument(documentId).MarkDeleted(removedAt, removedBy);
    }

    private void Attach(TextDocument document)
    {
        // Das Dokument gehört zum Mandanten seiner Gruppe. Bei einer neuen Gruppe setzt der
        // Speicher-Interceptor den Mandanten an beiden.
        if (TenantId != Guid.Empty)
        {
            document.SetTenant(TenantId);
        }

        _documents.Add(document);
    }

    private void EnsureNewDocumentId(TextDocumentId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Dokuments darf nicht leer sein.", nameof(id));
        }

        if (_documents.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(DocumentDuplicateRule, "Dieses Dokument ist bereits vorhanden.");
        }
    }

    private TextDocument FindActiveDocument(TextDocumentId documentId) =>
        _documents.FirstOrDefault(document => document.Id == documentId && !document.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            DocumentNotFoundRule,
            "Das Dokument wurde nicht gefunden oder ist bereits gelöscht.");
}
