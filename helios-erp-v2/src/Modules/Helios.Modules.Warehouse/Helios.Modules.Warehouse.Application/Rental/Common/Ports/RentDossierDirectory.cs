using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Rental.Common.Ports;

/// <summary>
/// Port zum Dossier für den Transfer (Entwurf Mietkonto 8.4; Gesamtplan 3.2: ohne <c>GetManyAsync</c>, Dossiers
/// über <see cref="IWarehouseNames.GetDossiersAsync"/>): Checklisten der Aufträge, Verknüpfung des neuen
/// Auftrags (R-67), Suche offener Ziel-Dossiers (R-62). Adapter:
/// <c>I/Warehouse/Rental/RentDossierDirectoryAdapter.cs</c> (Paket MV).
/// </summary>
public interface IRentDossierDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Checkliste je Auftrag in seinem Dossier.</summary>
    Task<IReadOnlyList<RentOrderChecklist>> GetOrderChecklistsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>Hängt den Auftrag mit der Checkliste ins Dossier (<c>EnsureDossierOrderLink</c>, wiederholbar).</summary>
    Task<Result> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken);

    /// <summary>Offene Dossiers des Bereichs, gesucht nach Nummer und Name, geblättert (R-62).</summary>
    Task<RentDossierPage> SearchOpenAsync(string? search, Guid departmentId, int page, int pageSize, CancellationToken cancellationToken);
}

/// <summary>Checkliste eines Auftrags in seinem Dossier.</summary>
public sealed record RentOrderChecklist(Guid OrderId, Guid DossierId, Guid? ChecklistId);

/// <summary>Eine Seite Dossiers (Gesamtplan 3.2: mit <see cref="WarehouseDossier"/>).</summary>
public sealed record RentDossierPage(IReadOnlyList<WarehouseDossier> Items, int TotalCount);

/// <summary>
/// Ersatz-Umsetzung, solange das Dossier nicht angeschlossen ist: leere Listen und Seiten; die Verknüpfung
/// scheitert mit «nicht verfügbar».
/// </summary>
public sealed class UnavailableRentDossierDirectory : IRentDossierDirectory
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "rent_dossier_directory";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<RentOrderChecklist>> GetOrderChecklistsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentOrderChecklist>>([]);

    /// <inheritdoc />
    public Task<Result> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<RentDossierPage> SearchOpenAsync(string? search, Guid departmentId, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult(new RentDossierPage([], 0));
}
