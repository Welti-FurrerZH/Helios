namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port P-5: Dossier → Auftrag, später Rechnung und Mietkonto (Geschäftskern-Vertrag 2.5;
// Entwurf «Dossier» 6.4, Paket 4)
// ---------------------------------------------------------------------------
//
// Adapter im Host (Welle 3, Paket V3-D): Integration/Project/Business/DossierClosingFactsAdapter.cs
// mit GetDossierOrderFacts; er füllt LatestOrderTaskDate, OrderCount und OrdersKnown = true.
// InvoicesKnown und RentAccountKnown bleiben false, bis jene Module gebaut sind. Bis dahin gilt die
// Ersatz-Umsetzung. Registrierung im Modul:
//   services.TryAddScoped<IDossierClosingFacts, UnavailableDossierClosingFacts>();

/// <summary>
/// Was der Abschluss eines Dossiers von Auftrag, Rechnung und Mietkonto wissen muss (R-26, R-27;
/// Altsystem <c>usp_PROJ_GetMaxDateForClosing</c>). Jeder Teil trägt ein Kennzeichen «bekannt»:
/// Ein unbekannter Teil ist nicht «leer», sondern ohne Antwort.
/// </summary>
/// <param name="LatestOrderTaskDate">Spätestes «Datum von» einer nicht gelöschten Etappe der nicht gelöschten Aufträge; nur mit <paramref name="OrdersKnown"/>.</param>
/// <param name="LatestInvoiceDate">Spätestes Rechnungsdatum der nicht gelöschten Rechnungen; nur mit <paramref name="InvoicesKnown"/>.</param>
/// <param name="HasOpenRentItems">Ein Mietartikel ist offen (Menge grösser als zurückgegeben, nicht geschlossen, nicht «Lagermiete»); nur mit <paramref name="RentAccountKnown"/>.</param>
/// <param name="OrderCount">Anzahl der nicht gelöschten Aufträge des Dossiers; nur mit <paramref name="OrdersKnown"/>.</param>
/// <param name="OrdersKnown">Der Auftrag hat geantwortet.</param>
/// <param name="InvoicesKnown">Die Rechnung hat geantwortet.</param>
/// <param name="RentAccountKnown">Das Mietkonto hat geantwortet.</param>
public sealed record DossierClosingFacts(
    DateOnly? LatestOrderTaskDate,
    DateOnly? LatestInvoiceDate,
    bool HasOpenRentItems,
    int OrderCount,
    bool OrdersKnown,
    bool InvoicesKnown,
    bool RentAccountKnown)
{
    /// <summary>Nichts ist bekannt: Antwort der Ersatz-Umsetzung.</summary>
    public static DossierClosingFacts Unknown { get; } = new(null, null, false, 0, false, false, false);

    /// <summary>Auftrag, Rechnung und Mietkonto haben geantwortet (<c>FactsComplete</c> der Abschlussprüfung).</summary>
    public bool IsComplete => OrdersKnown && InvoicesKnown && RentAccountKnown;
}

/// <summary>Liefert die Fakten für die Prüfung des Abschlussdatums eines Dossiers.</summary>
public interface IDossierClosingFacts
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Fakten zum Dossier. Ein Teil, dessen Modul nicht antworten kann, bleibt «unbekannt»;
    /// die Abfrage selbst scheitert nicht.
    /// </summary>
    Task<DossierClosingFacts> GetAsync(Guid dossierId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung (Vertrag 2.5, P-5): alles «unbekannt». Abschliessen lässt sich dann nur ein
/// Dossier ohne Aufträge (Entwurf 8.4, Paket 4).
/// </summary>
public sealed class UnavailableDossierClosingFacts : IDossierClosingFacts
{
    public bool IsAvailable => false;

    public Task<DossierClosingFacts> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult(DossierClosingFacts.Unknown);
}
