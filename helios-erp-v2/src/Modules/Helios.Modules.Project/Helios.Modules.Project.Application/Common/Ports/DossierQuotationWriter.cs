using FluentResults;

namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port P-7: Dossier → Offerte, Nachmeldung (Geschäftskern-Vertrag 2.5, S-2; Entwurf «Dossier» Paket 1)
// ---------------------------------------------------------------------------
//
// Adapter im Host (Welle 3, Paket V3-D): Integration/Project/Business/DossierQuotationWriterAdapter.cs
// mit AssignOfferCustomer. Bis dahin gilt die Ersatz-Umsetzung. Registrierung im Modul:
//   services.TryAddScoped<IDossierQuotationWriter, UnavailableDossierQuotationWriter>();

/// <summary>Schreibt in die Offerte, was das Dossier ihr nachmeldet (Anbieter: Modul Offerten).</summary>
public interface IDossierQuotationWriter
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Setzt den Kunden einer Offerte, die noch keinen trägt (Entwurf R-05a). Nachmeldung: der
    /// letzte Schritt des Befehls; wiederholbar, ohne Wirkung, wenn die Offerte schon einen Kunden hat.
    /// </summary>
    Task<Result> AssignCustomerAsync(Guid quotationId, Guid customerId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung (Vertrag 2.5, P-7): Erfolg ohne Wirkung.</summary>
public sealed class UnavailableDossierQuotationWriter : IDossierQuotationWriter
{
    public bool IsAvailable => false;

    public Task<Result> AssignCustomerAsync(Guid quotationId, Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
