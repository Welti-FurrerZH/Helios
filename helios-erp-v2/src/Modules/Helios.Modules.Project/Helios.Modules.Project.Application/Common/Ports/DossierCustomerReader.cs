namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port Dossier → Kunden (Entwurf «Dossier» 6.4, Paket 1)
// ---------------------------------------------------------------------------
//
// Adapter im Host: Integration/Project/Core/DossierCustomerReaderAdapter.cs
// (GetCustomerOption, ListCustomerOptionsByIds). Registrierung im Modul:
//   services.TryAddScoped<IDossierCustomerReader, UnavailableDossierCustomerReader>();

/// <summary>Was das Dossier von einem Kunden braucht.</summary>
/// <param name="Id">Id des Kunden.</param>
/// <param name="Number">Kundennummer.</param>
/// <param name="Name">Name des Kunden (Anzeigekopie im Dossier).</param>
/// <param name="IsActive">Kennzeichen «Aktiv».</param>
/// <param name="IsBlocked">«Kunde gesperrt».</param>
/// <param name="IsDeleted">Logisch gelöscht.</param>
public sealed record DossierCustomerInfo(Guid Id, int Number, string Name, bool IsActive, bool IsBlocked, bool IsDeleted);

/// <summary>Kunden nach Id, auch inaktive, gesperrte und gelöschte (Anbieter: Modul Kunden).</summary>
public interface IDossierCustomerReader
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Ein Kunde; <c>null</c>, wenn der Mandant ihn nicht kennt.</summary>
    Task<DossierCustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>
    /// Mehrere Kunden mit einem Aufruf für alle Ids einer Antwort (Vertrag 2.1, K-2). Unbekannte Ids
    /// fehlen; jeder Kunde erscheint einmal.
    /// </summary>
    Task<IReadOnlyList<DossierCustomerInfo>> FindManyAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Adapter fehlt (Vertrag M-5): kennt keinen Kunden. Befehle, die
/// einen Kunden prüfen müssen, lehnen deshalb ab, bevor sie fragen (<see cref="IsAvailable"/>).
/// </summary>
public sealed class UnavailableDossierCustomerReader : IDossierCustomerReader
{
    public bool IsAvailable => false;

    public Task<DossierCustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult<DossierCustomerInfo?>(null);

    public Task<IReadOnlyList<DossierCustomerInfo>> FindManyAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DossierCustomerInfo>>([]);
}
