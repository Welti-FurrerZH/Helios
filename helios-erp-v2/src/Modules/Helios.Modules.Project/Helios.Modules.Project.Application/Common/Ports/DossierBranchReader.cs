namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port Dossier → Systemverwaltung: Sparten (Entwurf «Dossier» 6.4, Paket 1)
// ---------------------------------------------------------------------------
//
// Adapter im Host: Integration/Project/Core/DossierBranchReaderAdapter.cs
// (ListDepartmentOptions mit gelöschten Einträgen). Registrierung im Modul:
//   services.TryAddScoped<IDossierBranchReader, UnavailableDossierBranchReader>();

/// <summary>Was das Dossier von einer Sparte braucht.</summary>
/// <param name="DepartmentId">Bereich, zu dem die Sparte gehört.</param>
/// <param name="BranchId">Id der Sparte.</param>
/// <param name="BranchNumber">Nummer der Sparte; Teil der Dossiernummer.</param>
/// <param name="IsDeleted">Die Sparte oder ihr Bereich ist gelöscht.</param>
public sealed record DossierBranchInfo(Guid DepartmentId, Guid BranchId, int BranchNumber, bool IsDeleted);

/// <summary>Sparten der Bereiche (Anbieter: Modul Systemverwaltung).</summary>
public interface IDossierBranchReader
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Sparte <paramref name="branchId"/> des Bereichs <paramref name="departmentId"/>, auch eine
    /// gelöschte; <c>null</c>, wenn es den Bereich nicht gibt oder die Sparte nicht zu ihm gehört.
    /// </summary>
    Task<DossierBranchInfo?> FindAsync(Guid departmentId, Guid branchId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Adapter fehlt (Vertrag M-5): kennt keine Sparte. Befehle, die eine
/// Sparte prüfen müssen, lehnen deshalb ab, bevor sie fragen (<see cref="IsAvailable"/>).
/// </summary>
public sealed class UnavailableDossierBranchReader : IDossierBranchReader
{
    public bool IsAvailable => false;

    public Task<DossierBranchInfo?> FindAsync(Guid departmentId, Guid branchId, CancellationToken cancellationToken) =>
        Task.FromResult<DossierBranchInfo?>(null);
}
