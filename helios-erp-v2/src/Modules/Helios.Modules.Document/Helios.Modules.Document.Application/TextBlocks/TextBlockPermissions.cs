namespace Helios.Modules.Document.Application.TextBlocks;

/// <summary>
/// Berechtigungen der Maske «Textblock» (Altsystem: Context <c>TextBlock</c>).
/// Sie werden in den Handlern auf dem Server geprüft.
/// </summary>
public static class TextBlockPermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog.</summary>
    public const string Prefix = "document.textblocks";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
