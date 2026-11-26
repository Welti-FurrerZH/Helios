namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Bereiche aus der Systemverwaltung (Entwurf Auftrag 6.1). Adapter (Paket 3):
/// <c>Integration/Order/Orders/DepartmentDirectoryAdapter.cs</c> mit
/// <c>ListDepartmentOptions(IncludeDeleted: true)</c>.
/// </summary>
public interface IDepartmentDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Der Bereich, auch ein gelöschter; <c>null</c>, wenn unbekannt.</summary>
    Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken);
}

/// <summary>Kurzangabe eines Bereichs.</summary>
/// <param name="Id">Id des Bereichs.</param>
/// <param name="Number">Nummer des Bereichs; bestimmt den Nummernblock der Aufträge (Entwurf 3.10).</param>
/// <param name="Abbreviation">Abkürzung.</param>
/// <param name="IsSchedulingDepartment">Kennzeichen Dispositionsbereich (<c>X:1274</c>).</param>
public sealed record DepartmentReference(Guid Id, int Number, string Abbreviation, bool IsSchedulingDepartment);

/// <summary>
/// Ersatz-Umsetzung, solange die Systemverwaltung nicht angeschlossen ist (Entwurf 6.1): kein Bereich.
/// Ohne Bereichsnummer lässt sich kein Auftrag anlegen.
/// </summary>
public sealed class UnavailableDepartmentDirectory : IDepartmentDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult<DepartmentReference?>(null);
}
