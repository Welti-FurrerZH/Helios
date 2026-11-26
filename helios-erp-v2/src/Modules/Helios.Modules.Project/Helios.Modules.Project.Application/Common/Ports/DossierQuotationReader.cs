namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port P-6: Dossier → Offerte (Geschäftskern-Vertrag 2.5; Entwurf «Dossier» Paket 1)
// ---------------------------------------------------------------------------
//
// Adapter im Host (Welle 3, Paket V3-D): Integration/Project/Business/DossierQuotationReaderAdapter.cs
// mit GetOfferSummaries. Bis dahin gilt die Ersatz-Umsetzung. Registrierung im Modul:
//   services.TryAddScoped<IDossierQuotationReader, UnavailableDossierQuotationReader>();

/// <summary>Kurzangaben einer Offerte, wie das Dossier sie braucht (Vertrag 2.6).</summary>
/// <param name="Id">Id der Offerte.</param>
/// <param name="Number">Offertnummer (Anzeigekopie im Dossier).</param>
/// <param name="DepartmentId">Bereich der Offerte.</param>
/// <param name="BranchId">Sparte der Offerte.</param>
/// <param name="CustomerId">Kunde der Offerte; leer, wenn sie noch keinen trägt.</param>
/// <param name="IsDeleted">Logisch gelöscht.</param>
public sealed record DossierQuotationInfo(Guid Id, string Number, Guid DepartmentId, Guid? BranchId, Guid? CustomerId, bool IsDeleted);

/// <summary>Offerten nach Id (Anbieter: Modul Offerten).</summary>
public interface IDossierQuotationReader
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Eine Offerte, auch eine gelöschte; <c>null</c>, wenn es sie nicht gibt.</summary>
    Task<DossierQuotationInfo?> FindAsync(Guid quotationId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung (Vertrag 2.5, P-6): liefert <c>null</c>. <c>CreateDossier</c> mit einer Offerte
/// ist dann ein Eingabefehler, und die Oberfläche blendet «Offerte wählen» aus.
/// </summary>
public sealed class UnavailableDossierQuotationReader : IDossierQuotationReader
{
    public bool IsAvailable => false;

    public Task<DossierQuotationInfo?> FindAsync(Guid quotationId, CancellationToken cancellationToken) =>
        Task.FromResult<DossierQuotationInfo?>(null);
}
