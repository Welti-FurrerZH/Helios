namespace Helios.Modules.Project.Application.Dossiers;

/// <summary>
/// Berechtigungen der Maske «Dossier» (Altsystem: Context <c>Project</c>; Entwurf 8.3). Sie werden
/// in den Handlern auf dem Server geprüft; im Altsystem setzte nur der Client sie durch (A-Dos-02).
/// </summary>
public static class DossierPermissions
{
    /// <summary>Präfix für den Menükatalog; dort zum Schlüssel «Project» einzutragen (Vertrag 5, V-13).</summary>
    public const string Prefix = "project.dossiers";

    /// <summary>Dossiers lesen und suchen.</summary>
    public const string View = Prefix + ".view";

    /// <summary>Dossiers anlegen und bearbeiten (Checkliste, Schritte, Aufträge hinzufügen und kopieren).</summary>
    public const string Edit = Prefix + ".edit";

    /// <summary>Einen Auftrag im Dossier löschen (wie im Original das Löschrecht der Maske).</summary>
    public const string Delete = Prefix + ".delete";

    /// <summary>Das erste Abschlussdatum setzen (A-Dos-08).</summary>
    public const string Close = Prefix + ".close";

    /// <summary>Ein bestehendes Abschlussdatum ändern oder entfernen (A-Dos-08).</summary>
    public const string ChangeClosing = Prefix + ".changeclosing";

    /// <summary>
    /// Kennzeichen «Administrator» der Zuordnung zur Firma. Das Modul verweist nicht auf die
    /// Systemverwaltung; dort heisst die Berechtigung <c>SystemAdminPermissions.Administrator</c>.
    /// Nur der Administrator wählt beim Anlegen einen fremden Bereich (R-02), ändert die
    /// Zuständigkeit (R-08), schaltet «Aktiv» (R-09) und sucht ausserhalb des eigenen Bereichs.
    /// </summary>
    public const string Administrator = "system.administrator";
}
