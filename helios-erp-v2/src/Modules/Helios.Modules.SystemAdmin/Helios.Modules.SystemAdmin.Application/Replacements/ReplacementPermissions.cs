namespace Helios.Modules.SystemAdmin.Application.Replacements;

/// <summary>
/// Berechtigungen der Maske «Benutzer Stellvertreter / Gruppenleiter» (Maskenschlüssel
/// <c>UserReplacement</c>). Die Schreibweise muss mit dem Eintrag in <c>MenuCatalog</c>
/// übereinstimmen.
/// </summary>
public static class ReplacementPermissions
{
    /// <summary>Schlüssel der Maske im Menükatalog.</summary>
    public const string ScreenKey = "UserReplacement";

    public const string Prefix = "systemadmin.replacements";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
