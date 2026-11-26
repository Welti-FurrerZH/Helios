namespace Helios.Modules.Document.Application.PrintLayouts;

/// <summary>
/// Berechtigungen der Maske «Drucklayout» (neu, ohne Gegenstück im Altsystem). Sie werden in den
/// Handlern auf dem Server geprüft.
/// </summary>
public static class PrintLayoutPermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog (Schlüssel «PrintLayout»).</summary>
    public const string Prefix = "document.printlayouts";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
