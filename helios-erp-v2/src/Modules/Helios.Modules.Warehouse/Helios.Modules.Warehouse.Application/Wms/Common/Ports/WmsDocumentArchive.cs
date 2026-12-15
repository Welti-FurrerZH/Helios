using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Wms.Common.Ports;

/// <summary>Port zur Dokumentablage (Anbieter nicht gebaut; Entwurf «WMS-Kern» 6.1).</summary>
public interface IWmsDocumentArchive
{
    /// <summary>Die Dokumentablage ist angeschlossen.</summary>
    bool IsAvailable { get; }

    /// <summary>Legt ein Dokument der Etappe ab und liefert seine Id in der Ablage.</summary>
    Task<Result<Guid>> StoreTaskDocumentAsync(Guid orderId, Guid taskId, string fileName, string contentType, byte[] content, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: nicht angeschlossen; der Lieferschein bleibt in <c>wms_task_documents</c> (WA).
/// </summary>
public sealed class UnavailableWmsDocumentArchive : IWmsDocumentArchive
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "wms_document_archive";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<Guid>> StoreTaskDocumentAsync(Guid orderId, Guid taskId, string fileName, string contentType, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable(PortName)));
}
