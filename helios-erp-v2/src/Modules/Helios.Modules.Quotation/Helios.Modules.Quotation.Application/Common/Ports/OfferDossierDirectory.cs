namespace Helios.Modules.Quotation.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port P-8 Offerte → Dossier (Geschäftskern-Vertrag 2.5; Entwurf Offerte 6.2, Paket 7)
// ---------------------------------------------------------------------------
//
// Adapter im Host (Welle 3, Paket V3-O): Integration/Quotation/OfferHandover/OfferDossierDirectoryAdapter.cs
// mit FindDossiersByQuotation des Dossiers. Registrierung im Modul:
//   services.TryAddScoped<IOfferDossierDirectory, UnavailableOfferDossierDirectory>();

/// <summary>Ein nicht gelöschtes Dossier, das die Offerte führt (Vertrag 2.6).</summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="Number">Dossiernummer; <c>null</c>, solange das Dossier keine trägt.</param>
/// <param name="IsLocked">Das Dossier ist nicht aktiv oder abgeschlossen (Vertrag 2.9).</param>
public sealed record OfferDossierRef(Guid DossierId, long? Number, bool IsLocked);

/// <summary>
/// Welche Dossiers eine Offerte führen (Anbieter: Modul Projekt). Die Offerte speichert keinen
/// Verweis auf ein Dossier (Vertrag 1.4); sie fragt hier, z. B. vor dem Löschen (Vertrag 2.2).
/// </summary>
public interface IOfferDossierDirectory
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Die nicht gelöschten Dossiers, die diese Offerte führen; leer, wenn keines.</summary>
    /// <param name="offerId">Die Offerte.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<OfferDossierRef>> FindDossiersAsync(Guid offerId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Adapter fehlt (Vertrag M-5): kennt kein Dossier. Folgen: Das
/// Löschverbot wegen eines Dossiers ruht, <c>GetOfferCapabilities.Dossiers</c> ist <c>false</c>.
/// </summary>
public sealed class UnavailableOfferDossierDirectory : IOfferDossierDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<OfferDossierRef>> FindDossiersAsync(Guid offerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OfferDossierRef>>([]);
}
