using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Port <see cref="IWmsDossierGateway"/> des WMS (Entwurf «WMS-Kern» 6.1) über die Angebote des Dossiers: Monatsdossier
/// (<see cref="EnsureWarehouseMonthDossier"/>, WR-55), Verknüpfung (<see cref="EnsureDossierOrderLink"/>, gebaut) und
/// Vorgabe der Auftrags-Checkliste. Nur <c>sender.Send</c>.
/// </summary>
/// <remarks>
/// <see cref="EnsureDossierOrderLink"/> verlangt das Recht <c>project.dossiers.edit</c>; der Portal-Systembenutzer braucht
/// es deshalb in <c>ModulePermissions</c> (Teil 4 B-7).
/// </remarks>
internal sealed class WmsDossierGatewayAdapter(ISender sender) : IWmsDossierGateway
{
    public bool IsAvailable => true;

    public async Task<Result<Guid>> EnsureMonthDossierAsync(WmsMonthDossierRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await SendAsync(
            nameof(EnsureWarehouseMonthDossier),
            new EnsureWarehouseMonthDossier(
                request.CustomerId,
                request.DepartmentId,
                request.BranchId,
                request.Year,
                request.Month,
                request.Name1,
                request.ResponsibleUserId,
                request.ConsultantUserId,
                request.SalesUserId),
            cancellationToken);
    }

    public async Task<Result<Guid>> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken) =>
        await SendAsync(nameof(EnsureDossierOrderLink), new EnsureDossierOrderLink(dossierId, orderId, checklistId), cancellationToken);

    public async Task<Guid?> GetDefaultOrderChecklistAsync(Guid branchId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetDefaultWarehouseOrderChecklist(branchId), cancellationToken);
        if (result.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(GetDefaultWarehouseOrderChecklist), result);
        }

        return result.Value;
    }

    private async Task<Result<Guid>> SendAsync(string command, IRequest<Result<Guid>> request, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.Send(request, cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result.Fail<Guid>(WmsOrderGatewayAdapter.ConflictOf(command, exception));
        }
    }
}
