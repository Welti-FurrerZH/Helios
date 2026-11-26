using Helios.Shared.Application.Business;

namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Port P-2 (Vertrag 2.5): Vorgaben und Zustand der Dossiers. Adapter:
/// <c>Integration/Order/Orders/DossierDirectoryAdapter.cs</c> (Welle 3, Paket V3-A) mit
/// <c>GetDossierSummaries</c>; Listen mit allen Ids in einem Aufruf (K-2), über 200 Ids aufgeteilt (K-6).
/// </summary>
public interface IDossierDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Das Dossier, auch ein inaktives oder gelöschtes; <c>null</c>, wenn es unbekannt ist.</summary>
    Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken);

    /// <summary>Die Dossiers mit diesen Ids in einem Aufruf; unbekannte fehlen.</summary>
    Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken);
}

/// <summary>
/// Kurzangabe eines Dossiers (Vertrag 2.6, 2.9): Zustand statt Abschlussart (Entscheid 2).
/// </summary>
/// <param name="Id">Id des Dossiers.</param>
/// <param name="Number">Dossiernummer.</param>
/// <param name="CustomerId">Debitor des Dossiers.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="Responsibles">Die drei Zuständigen (K-5).</param>
/// <param name="OrderDate">Bestelldatum des Dossiers (alt <c>dtmDateTo</c>).</param>
/// <param name="QuotationId">Offerte, die das Dossier führt.</param>
/// <param name="IsActive">«Aktiv».</param>
/// <param name="IsOpen">Abschlussdatum leer oder nicht vor heute.</param>
/// <param name="ClosingDate">Abschlussdatum, auch in der Zukunft.</param>
/// <param name="IsDeleted">Das Dossier ist gelöscht.</param>
public sealed record DossierReference(
    Guid Id,
    long? Number,
    Guid? CustomerId,
    Guid DepartmentId,
    Guid? BranchId,
    BusinessResponsibles Responsibles,
    DateOnly? OrderDate,
    Guid? QuotationId,
    bool IsActive,
    bool IsOpen,
    DateOnly? ClosingDate,
    bool IsDeleted)
{
    /// <summary>Gesperrt: nicht aktiv oder nicht offen (Vertrag 2.9; dieselbe Regel in allen Masken).</summary>
    public bool IsLocked => !IsActive || !IsOpen;
}

/// <summary>
/// Ersatz-Umsetzung, solange das Dossier nicht angeschlossen ist (Vertrag 2.5, P-2): kein Dossier,
/// leere Listen. Folgen: R-33 ruht, <c>CreateOrder</c> nur ohne <c>DossierId</c>, Listen ohne
/// Dossiernummer.
/// </summary>
public sealed class UnavailableDossierDirectory : IDossierDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult<DossierReference?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DossierReference>>([]);
}
