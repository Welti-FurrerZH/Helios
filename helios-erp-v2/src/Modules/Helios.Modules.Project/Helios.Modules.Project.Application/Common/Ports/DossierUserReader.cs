namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port Dossier → Systemverwaltung: Benutzer (Entwurf «Dossier» 6.4, Paket 1; Vertrag 5, VA-1)
// ---------------------------------------------------------------------------
//
// Adapter im Host: Integration/Project/Core/DossierUserReaderAdapter.cs
// (GetUserOption, ListUserOptionsByIds). Registrierung im Modul:
//   services.TryAddScoped<IDossierUserReader, UnavailableDossierUserReader>();

/// <summary>Was das Dossier von einem Benutzer braucht.</summary>
/// <param name="Id">Id des Benutzers.</param>
/// <param name="DisplayName">Angezeigter Name.</param>
/// <param name="DepartmentId">Bereich des Benutzers in der Firma der Sitzung; <c>null</c> ohne Bereich.</param>
/// <param name="IsFieldStaff">«Aussendienst».</param>
/// <param name="IsMiddleman">«Vermittler».</param>
/// <param name="CanLockCustomers">«Kann Kunde sperren».</param>
/// <param name="CanTransferOrders">«Auftragstransfer».</param>
/// <param name="IsLocked">«Gesperrt».</param>
public sealed record DossierUserInfo(
    Guid Id,
    string DisplayName,
    Guid? DepartmentId,
    bool IsFieldStaff,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanTransferOrders,
    bool IsLocked)
{
    /// <summary>Logisch gelöscht: steht nicht mehr zur Auswahl.</summary>
    public bool IsDeleted { get; init; }

    /// <summary>Der Benutzer ist der Firma der Sitzung zugeordnet; sonst trägt er keinen Bereich.</summary>
    public bool IsCompanyMember { get; init; } = true;

    /// <summary>Steht der Benutzer für eine neue Auswahl zur Verfügung?</summary>
    public bool IsSelectable => IsCompanyMember && !IsLocked && !IsDeleted;
}

/// <summary>Benutzer nach Id, auch gesperrte, gelöschte und nicht mehr zugeordnete (Anbieter: Systemverwaltung).</summary>
public interface IDossierUserReader
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Ein Benutzer; <c>null</c>, wenn es ihn nicht gibt.</summary>
    Task<DossierUserInfo?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Mehrere Benutzer mit einem Aufruf für alle Ids (Vertrag 2.1, K-2). Unbekannte Ids fehlen;
    /// jeder Benutzer erscheint einmal. Ergänzt gegenüber Entwurf 6.4, damit «Dossier aktivieren»
    /// die drei Zuständigen und den angemeldeten Benutzer mit einer Abfrage prüft.
    /// </summary>
    Task<IReadOnlyList<DossierUserInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Adapter fehlt (Vertrag M-5): kennt keinen Benutzer. Befehle und
/// Abfragen, die Benutzer prüfen müssen, lehnen deshalb ab, bevor sie fragen (<see cref="IsAvailable"/>).
/// </summary>
public sealed class UnavailableDossierUserReader : IDossierUserReader
{
    public bool IsAvailable => false;

    public Task<DossierUserInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<DossierUserInfo?>(null);

    public Task<IReadOnlyList<DossierUserInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DossierUserInfo>>([]);
}
