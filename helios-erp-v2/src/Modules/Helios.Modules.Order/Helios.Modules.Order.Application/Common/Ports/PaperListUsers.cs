namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Bereich eines Benutzers für die Masken rund um den Materialschein (Entwurf Materialschein L-12,
/// F-Ms-02, 6.2): fester Bereich der Maske «Auftragsscheine drucken» und Drucklayout des leeren
/// Scheins. Adapter (Paket PL): <c>Integration/Order/PaperLists/PaperListUsersAdapter.cs</c> mit
/// <c>GetUserOption(userId)</c> der Systemverwaltung.
/// </summary>
public interface IPaperListUsers
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Der Bereich des Benutzers; <c>null</c>, wenn er keinen hat oder unbekannt ist.</summary>
    /// <param name="userId">Der Benutzer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange die Systemverwaltung nicht angeschlossen ist: kein Bereich. Dann
/// entscheidet allein das Recht (L-12), und der leere Schein trägt das Layout der Firma.
/// </summary>
public sealed class UnavailablePaperListUsers : IPaperListUsers
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(null);
}
