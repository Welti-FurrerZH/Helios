namespace Helios.Modules.Project.Application.Checklists;

/// <summary>
/// Berechtigungen der Maske «Projektcheckliste» (Altsystem: Context <c>ProjectChecklist</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class ProjectChecklistPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «ProjectChecklist» eingetragen sein.</summary>
    public const string Prefix = "project.checklists";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
