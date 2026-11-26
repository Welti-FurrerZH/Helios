namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// Angaben zu Benutzern aus der Systemverwaltung (Entwurf Offerte 6.2, Paket 1; Muster Vertrag 1.1,
/// M-2): der Bereich eines Benutzers in der Firma der Sitzung und die Zuordnung der alten
/// Benutzernummern der Vorgaben. Ob jemand Administrator ist, sagt das Recht
/// <c>system.administrator</c> der Sitzung; dafür braucht es diesen Port nicht.
/// Adapter im Host: <c>Integration/Quotation/Offers/OfferUserContextAdapter.cs</c>.
/// </summary>
public interface IOfferUserContext
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Bereich, in dem der Benutzer in der Firma der Sitzung arbeitet; <c>null</c> ohne Bereich oder unbekannt.</summary>
    /// <param name="userId">Id des Benutzers.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Id des nicht gesperrten Benutzers der Firma mit dieser alten Benutzernummer (Vorgaben
    /// <c>Helios:Quotation:Default…UserLegacyId</c>); <c>null</c>, wenn es ihn nicht gibt.
    /// </summary>
    /// <param name="legacyId">Benutzernummer des Altsystems (<c>intUserID</c>).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Guid?> FindUserIdByLegacyIdAsync(int legacyId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (M-5): kein Bereich, keine Vorgaben.
/// Folgen: Wer nicht Administrator ist, kann keine Offerte anlegen und findet in der Suche nichts;
/// Berater und Verkäufer einer neuen Offerte bleiben leer.
/// </summary>
public sealed class UnavailableOfferUserContext : IOfferUserContext
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<Guid?>(null);

    /// <inheritdoc />
    public Task<Guid?> FindUserIdByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) => Task.FromResult<Guid?>(null);
}
