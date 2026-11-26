using FluentResults;

namespace Helios.Api.Integration.Invoice.Dossiers;

/// <summary>
/// Was die Adapter des Dossiers von der Rechnung brauchen (Entwurf Rechnung 6.5; Vertrag 2.5, P-4
/// und P-5): spätestes Rechnungsdatum eines Dossiers und die Suche nach Rechnungsnummer. Die
/// Schnittstelle gehört dem Host: Sie hält die beiden Adapter des Dossiers
/// (<c>DossierClosingFactsAdapter</c>, <c>DossierRelatedSearchAdapter</c>) frei vom Modul Rechnung
/// und ist nur eingetragen, wenn die Rechnung angeschlossen ist
/// (<see cref="InvoiceIntegrationRegistration.AddHeliosInvoiceIntegration"/>). Ohne Eintrag verhalten
/// sich die beiden Adapter wie vor dem Bau der Rechnung.
/// </summary>
internal interface IDossierInvoiceLink
{
    /// <summary>Anzahl und spätestes Datum der nicht gelöschten Rechnungen eines Dossiers (DE R-26, R-79).</summary>
    Task<Result<DossierInvoiceLinkFacts>> GetFactsAsync(Guid dossierId, CancellationToken cancellationToken);

    /// <summary>
    /// Dossiers mit einer nicht gelöschten Rechnung im Nummernbereich; höchstens
    /// <paramref name="limit"/> (1 bis <see cref="MaxLimit"/>). Wer «mehr» erkennen will, fragt mit
    /// «Limit + 1».
    /// </summary>
    Task<Result<IReadOnlyList<Guid>>> FindDossierIdsAsync(long? numberFrom, long? numberTo, int limit, CancellationToken cancellationToken);

    /// <summary>Höchstzahl der Dossiers je Suche (Grenze des Angebots der Rechnung, <c>FindDossierIdsByInvoiceNumber</c>).</summary>
    public const int MaxLimit = 10_000;
}

/// <summary>Angaben der Rechnungen eines Dossiers für dessen Abschluss.</summary>
/// <param name="InvoiceCount">Anzahl nicht gelöschter Rechnungen.</param>
/// <param name="LatestInvoiceDate">Spätestes Rechnungsdatum; leer ohne Rechnung.</param>
internal sealed record DossierInvoiceLinkFacts(int InvoiceCount, DateOnly? LatestInvoiceDate);
