using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Wms.Common.Ports;

/// <summary>Monatsdossier eines Lagerkunden (WR-55): Monat und Jahr des Ausführungsdatums.</summary>
public sealed record WmsMonthDossierRequest(
    Guid CustomerId,
    Guid DepartmentId,
    Guid BranchId,
    int Year,
    int Month,
    string Name1,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId);

/// <summary>Port zum Dossier (Anbieter Dossier; Entwurf «WMS-Kern» 6.1).</summary>
public interface IWmsDossierGateway
{
    /// <summary>Das Dossier ist angeschlossen.</summary>
    bool IsAvailable { get; }

    /// <summary>Sucht oder legt das Monatsdossier an (wiederholbar; WR-55).</summary>
    Task<Result<Guid>> EnsureMonthDossierAsync(WmsMonthDossierRequest request, CancellationToken cancellationToken);

    /// <summary>Verbindet Dossier und Auftrag (wiederholbar).</summary>
    Task<Result<Guid>> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken);

    /// <summary>Die erste Auftrags-Checkliste der Sparte, sonst <c>null</c>.</summary>
    Task<Guid?> GetDefaultOrderChecklistAsync(Guid branchId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: <c>integration.wms_dossier_gateway.unavailable</c>; keine Checkliste.</summary>
public sealed class UnavailableWmsDossierGateway : IWmsDossierGateway
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "wms_dossier_gateway";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<Guid>> EnsureMonthDossierAsync(WmsMonthDossierRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result<Guid>> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Guid?> GetDefaultOrderChecklistAsync(Guid branchId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(null);
}
