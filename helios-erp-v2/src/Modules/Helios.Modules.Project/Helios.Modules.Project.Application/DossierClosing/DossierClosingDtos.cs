namespace Helios.Modules.Project.Application.DossierClosing;

/// <summary>Stand der Abschlussprüfung eines Dossiers für den Dialog «Projekt schliessen» (Entwurf 8.3).</summary>
/// <param name="ClosingDate">Das heutige Abschlussdatum; leer = offen.</param>
/// <param name="EarliestClosingDate">Frühestes zulässiges Abschlussdatum (R-26); leer ohne Einschränkung oder ohne Antwort.</param>
/// <param name="HasOpenRentItems">«Offenes Mietartikelkonto»: kein Abschluss möglich (R-27).</param>
/// <param name="FactsComplete">Auftrag, Rechnung und Mietkonto haben geantwortet; sonst lässt sich nur ein Dossier ohne Aufträge abschliessen.</param>
/// <param name="CanSet">Der Benutzer darf jetzt ein erstes Abschlussdatum setzen (Recht <c>close</c> oder «Kann Kunde sperren»; Dossier aktiv).</param>
/// <param name="CanChange">Der Benutzer darf jetzt ein bestehendes Abschlussdatum ändern oder entfernen (Recht <c>changeclosing</c> oder «Kann Kunde sperren»; Dossier aktiv).</param>
/// <param name="Version">Versionsmarke des Dossiers für <c>SetDossierClosingDate</c>.</param>
public sealed record DossierClosingDto(
    DateOnly? ClosingDate,
    DateOnly? EarliestClosingDate,
    bool HasOpenRentItems,
    bool FactsComplete,
    bool CanSet,
    bool CanChange,
    uint Version);

/// <summary>
/// Sperrzustand eines Dossiers für die Oberflächen von Auftrag und Rechnung (Entwurf 6.5;
/// Vertrag 2.9). Der Server des Auftrags fragt über <c>GetDossierSummaries</c>, nicht hier.
/// </summary>
/// <param name="IsLocked">Gesperrt: inaktiv oder Abschlussdatum vor heute (eine Regel für alle Masken, A-Dos-09).</param>
/// <param name="IsActive">«Aktiv».</param>
/// <param name="ClosingDate">Abschlussdatum, auch wenn es in der Zukunft liegt.</param>
public sealed record DossierLockStateDto(Guid DossierId, bool IsLocked, bool IsActive, DateOnly? ClosingDate);
