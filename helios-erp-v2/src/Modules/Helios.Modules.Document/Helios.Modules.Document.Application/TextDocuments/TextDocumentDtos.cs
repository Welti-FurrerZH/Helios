using Helios.Modules.Document.Domain.TextDocuments;

namespace Helios.Modules.Document.Application.TextDocuments;

/// <summary>Die Angaben eines Dokuments beim Anlegen und Ändern.</summary>
/// <param name="Language">Sprache der Vorlage (de, fr, it, en); leer, wenn sie für alle Sprachen gilt.</param>
/// <param name="Description">Beschreibung; Pflicht.</param>
/// <param name="PathPart">Unterordner unter dem Vorlagenpfad des Bereichs; darf leer sein.</param>
/// <param name="FileName">Dateiname der Vorlage ohne Verzeichnis; Pflicht.</param>
/// <param name="SourceDirectory">Verzeichnis, in dem die Vorlage bei der Erfassung lag; nur zur Auskunft.</param>
/// <param name="FirstPageTray">Papierschacht der ersten Seite; leer für die Vorgabe des Bereichs.</param>
/// <param name="OtherPagesTray">Papierschacht der Folgeseiten; leer für die Vorgabe des Bereichs.</param>
public sealed record TextDocumentFieldsDto(
    int SortOrder,
    string? Language,
    string? Description,
    string? PathPart,
    string? FileName,
    string? SourceDirectory = null,
    string? FirstPageTray = null,
    string? OtherPagesTray = null);

/// <summary>Dokument, wie die Maske «Dokumente» es zeigt.</summary>
/// <param name="Language">Sprache der Vorlage; <c>null</c>, wenn sie für alle Sprachen gilt.</param>
/// <param name="PathPart">Unterordner unter dem Vorlagenpfad des Bereichs, mit <c>\</c> als Trennzeichen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record TextDocumentDto(
    Guid Id,
    int SortOrder,
    string? Language,
    string Description,
    string PathPart,
    string FileName,
    string SourceDirectory,
    string FirstPageTray,
    string OtherPagesTray,
    uint Version);

/// <summary>Gruppe mit ihren nicht gelöschten Dokumenten, sortiert nach Sortierung und Beschreibung.</summary>
/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record TextDocumentGroupDto(
    Guid Id,
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    uint Version,
    IReadOnlyList<TextDocumentDto> Documents);

/// <summary>Dokument für die Auswahl in anderen Masken.</summary>
/// <param name="Language">Sprache der Vorlage; <c>null</c>, wenn sie für alle Sprachen gilt.</param>
/// <param name="RelativePath">
/// Teilpfad und Dateiname als ein Pfad relativ zum Vorlagenpfad des Bereichs (Trennzeichen
/// <c>\</c>). Der Aufrufer hängt ihn an den Vorlagenpfad des Bereichs.
/// </param>
public sealed record TextDocumentOptionDto(
    Guid Id,
    int SortOrder,
    string? Language,
    string Description,
    string PathPart,
    string FileName,
    string RelativePath,
    string FirstPageTray,
    string OtherPagesTray);

/// <summary>Gruppe mit ihren Dokumenten für die Auswahl in anderen Masken.</summary>
/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
public sealed record TextDocumentGroupOptionDto(
    Guid Id,
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    IReadOnlyList<TextDocumentOptionDto> Documents);

/// <summary>Papierschächte, die für den Druck einer Vorlage hinterlegt sind.</summary>
/// <param name="Found">Ein Dokument mit diesem Dateinamen ist erfasst.</param>
/// <param name="FirstPageTray">Schacht der ersten Seite; leer, wenn keiner hinterlegt ist.</param>
/// <param name="OtherPagesTray">Schacht der Folgeseiten; leer, wenn keiner hinterlegt ist.</param>
public sealed record TextDocumentTraysDto(bool Found, string FirstPageTray, string OtherPagesTray)
{
    public static TextDocumentTraysDto None { get; } = new(false, string.Empty, string.Empty);
}

internal static class TextDocumentMapping
{
    public static TextDocumentData ToDomain(this TextDocumentFieldsDto? fields) =>
        fields is null
            ? new TextDocumentData(0, null, null, null, null)
            : new TextDocumentData(
                fields.SortOrder,
                fields.Language,
                fields.Description,
                fields.PathPart,
                fields.FileName,
                fields.SourceDirectory,
                fields.FirstPageTray,
                fields.OtherPagesTray);

    public static TextDocumentGroupDto ToDto(this TextDocumentGroup group) =>
        new(
            group.Id.Value,
            group.DepartmentId,
            group.SortOrder,
            group.Name,
            group.Version,
            Sorted(group.ActiveDocuments)
                .Select(document => new TextDocumentDto(
                    document.Id.Value,
                    document.SortOrder,
                    document.Language,
                    document.Description,
                    document.PathPart,
                    document.FileName,
                    document.SourceDirectory,
                    document.FirstPageTray,
                    document.OtherPagesTray,
                    document.Version))
                .ToList());

    /// <param name="group">Die Gruppe.</param>
    /// <param name="language">Nur Dokumente dieser Sprache und solche ohne Sprache; <c>null</c> für alle.</param>
    public static TextDocumentGroupOptionDto ToOptionDto(this TextDocumentGroup group, string? language) =>
        new(
            group.Id.Value,
            group.DepartmentId,
            group.SortOrder,
            group.Name,
            Sorted(group.ActiveDocuments)
                .Where(document => language is null || document.Language is null || document.Language == language)
                .Select(document => new TextDocumentOptionDto(
                    document.Id.Value,
                    document.SortOrder,
                    document.Language,
                    document.Description,
                    document.PathPart,
                    document.FileName,
                    document.RelativePath,
                    document.FirstPageTray,
                    document.OtherPagesTray))
                .ToList());

    /// <summary>
    /// Nach der Sortierung wie im Altsystem (<c>usp_SYST_GetTextDocumentGroup</c>: <c>ORDER BY intSort</c>);
    /// bei gleicher Sortierung nach dem Namen, damit die Reihenfolge feststeht.
    /// </summary>
    public static IEnumerable<TextDocumentGroup> Sorted(IEnumerable<TextDocumentGroup> groups) =>
        groups
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.CreatedAt)
            .ThenBy(group => group.Id.Value);

    /// <summary>Nach der Sortierung wie im Altsystem (<c>usp_SYST_GetTextDocument</c>), dann nach der Beschreibung.</summary>
    public static IEnumerable<TextDocument> Sorted(IEnumerable<TextDocument> documents) =>
        documents
            .OrderBy(document => document.SortOrder)
            .ThenBy(document => document.Description, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(document => document.CreatedAt)
            .ThenBy(document => document.Id.Value);
}
