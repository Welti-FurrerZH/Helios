namespace Helios.Modules.Document.Application.Templates;

/// <summary>
/// Berechtigungen der Maske «Druckvorlage» (Altsystem: Context <c>Template</c>).
/// Sie werden in den Handlern auf dem Server geprüft.
/// </summary>
public static class TemplatePermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog (Schlüssel «Template»).</summary>
    public const string Prefix = "document.templates";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
