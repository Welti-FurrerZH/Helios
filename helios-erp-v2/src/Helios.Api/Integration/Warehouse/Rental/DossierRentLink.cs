using FluentResults;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// Was der Abschluss des Dossiers vom Mietkonto braucht (Entwurf Mietkonto 6.3, 8.6; R-43, DE R-27):
/// offene Mietartikel des Dossiers. Die Schnittstelle gehört dem Host wie <c>IDossierInvoiceLink</c>:
/// Sie hält <c>DossierClosingFactsAdapter</c> frei vom Modul Lager und ist nur eingetragen, wenn das
/// Mietkonto angeschlossen ist (<see cref="RentalIntegrationRegistration.AddWarehouseRentalIntegration"/>).
/// Ohne Eintrag bleibt das Mietkonto für den Abschluss «unbekannt».
/// </summary>
internal interface IDossierRentLink
{
    /// <summary>Offene Mietartikel der nicht gelöschten Aufträge des Dossiers.</summary>
    Task<Result<DossierRentLinkFacts>> GetFactsAsync(Guid dossierId, CancellationToken cancellationToken);
}

/// <summary>Offene Mietartikel eines Dossiers für dessen Abschluss.</summary>
/// <param name="HasOpenRentItems">Mindestens ein offener Mietartikel.</param>
/// <param name="OpenLineCount">Anzahl offener Positionen des Mietkontos.</param>
internal sealed record DossierRentLinkFacts(bool HasOpenRentItems, int OpenLineCount);
