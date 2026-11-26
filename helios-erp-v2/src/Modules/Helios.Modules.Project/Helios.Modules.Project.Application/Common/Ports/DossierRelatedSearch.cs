namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port P-4: Dossier → Auftrag (später auch Rechnung) (Geschäftskern-Vertrag 2.5; Entwurf «Dossier» Paket 1)
// ---------------------------------------------------------------------------
//
// Adapter im Host (Welle 3, Paket V3-D): Integration/Project/Business/DossierRelatedSearchAdapter.cs
// mit FindDossierIdsByOrderCriteria. Bis dahin gilt die Ersatz-Umsetzung. Registrierung im Modul:
//   services.TryAddScoped<IDossierRelatedSearch, UnavailableDossierRelatedSearch>();

/// <summary>
/// Suchangaben der Dossiersuche, die Auftrag und Rechnung betreffen (Vertrag 2.6). Ohne Abgangs-
/// und Ankunftshafen: Die beiden Felder tragen im Original anderes (Vertrag 2.9; D-Dos-14).
/// </summary>
public sealed record DossierRelatedCriteria(
    int? OrderNumberFrom,
    int? OrderNumberTo,
    long? InvoiceNumberFrom,
    long? InvoiceNumberTo,
    string? OrderTitle,
    DateOnly? TaskDateFrom,
    DateOnly? TaskDateTo,
    string? CustomerReference,
    decimal? VolumeM3,
    int? CarrierType,
    string? EtsCity,
    string? EtaCity,
    string? LoadingCity,
    string? UnloadingCity)
{
    /// <summary><c>true</c>, wenn keine Angabe gesetzt ist; dann schränkt der Datensatz nicht ein.</summary>
    public bool IsEmpty =>
        OrderNumberFrom is null && OrderNumberTo is null && InvoiceNumberFrom is null && InvoiceNumberTo is null
        && string.IsNullOrWhiteSpace(OrderTitle) && TaskDateFrom is null && TaskDateTo is null
        && string.IsNullOrWhiteSpace(CustomerReference) && VolumeM3 is null && CarrierType is null
        && string.IsNullOrWhiteSpace(EtsCity) && string.IsNullOrWhiteSpace(EtaCity)
        && string.IsNullOrWhiteSpace(LoadingCity) && string.IsNullOrWhiteSpace(UnloadingCity);
}

/// <summary>Sucht Dossiers über Angaben ihrer Aufträge und Rechnungen.</summary>
public interface IDossierRelatedSearch
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Ids der Dossiers mit mindestens einem passenden Auftrag bzw. einer passenden Rechnung; höchstens <paramref name="limit"/> + 1.</summary>
    Task<IReadOnlyList<Guid>> FindDossierIdsAsync(DossierRelatedCriteria criteria, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung (Vertrag 2.5, P-4): findet nichts. <c>SearchDossiers</c> mit solchen Angaben ist
/// dann ein Eingabefehler; die Oberfläche zeigt die Felder nicht.
/// </summary>
public sealed class UnavailableDossierRelatedSearch : IDossierRelatedSearch
{
    public bool IsAvailable => false;

    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(DossierRelatedCriteria criteria, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);
}
