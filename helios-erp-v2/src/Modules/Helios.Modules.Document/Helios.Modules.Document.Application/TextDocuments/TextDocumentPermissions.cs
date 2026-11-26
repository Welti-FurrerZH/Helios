namespace Helios.Modules.Document.Application.TextDocuments;

/// <summary>
/// Berechtigungen der Maske «Dokumente» (Altsystem: Context <c>TextDocument</c>).
/// Sie werden in den Handlern auf dem Server geprüft.
/// </summary>
public static class TextDocumentPermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog.</summary>
    public const string Prefix = "document.textdocuments";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
