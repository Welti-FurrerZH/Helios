using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Project.Business;

/// <summary>
/// Adapter des Ports <see cref="IDossierOrderGateway"/> (P-3, Dossier → Auftrag; Geschäftskern-Vertrag
/// 2.5, Paket V3-D): spricht das Modul Aufträge nur über MediatR an (<see cref="ListOrdersOfDossier"/>,
/// <see cref="CreateOrder"/>, <see cref="CopyOrder"/>, <see cref="DeleteOrder"/>,
/// <see cref="MoveOrderToDossier"/>), übersetzt die Kurzangaben und reicht jeden Fehler des Auftrags
/// unverändert durch. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Jeder Befehl läuft beim Auftrag mit seiner eigenen Speicherklammer und speichert dabei auch die
/// offenen Änderungen des Dossiers (Vertrag 1.2). Das Dossier ruft die schreibenden Methoden deshalb
/// vor seinen eigenen Änderungen auf (S-1); der Adapter ändert daran nichts.
/// </para>
/// <para>
/// Verschieben: <see cref="MoveOrderToDossier"/> nimmt einen Auftrag und liefert nur die
/// mitverschobenen Unteraufträge (Vertrag 2.4, Entscheid 3). Der Port verlangt dagegen alle
/// verschobenen Ids; der Adapter nimmt deshalb je gewähltem Auftrag dessen Id dazu. Er ruft den
/// Befehl je gewähltem Auftrag einmal und bricht beim ersten Fehler ab (Vertrag P-3); was bis dahin
/// verschoben ist, bleibt verschoben (S-6).
/// </para>
/// </remarks>
internal sealed class DossierOrderGatewayAdapter(ISender sender) : IDossierOrderGateway
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DossierOrderSummary>>> ListAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListOrdersOfDossier(dossierId), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DossierOrderSummary>>(result.Errors);
        }

        IReadOnlyList<DossierOrderSummary> orders = result.Value.Select(ToSummary).ToList();
        return Result.Ok(orders);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Mit Dossier holt der Auftrag Bereich, Sparte, Debitor und Zuständige selbst über seinen Port
    /// zum Dossier (Vertrag 1.5, Schritt 2); Kunde, Bereich und Sparte bleiben deshalb leer.
    /// </remarks>
    public Task<Result<Guid>> CreateAsync(Guid dossierId, Guid? quotationId, CancellationToken cancellationToken) =>
        sender.Send(new CreateOrder(DossierId: dossierId, QuotationId: quotationId), cancellationToken);

    /// <inheritdoc />
    public Task<Result<Guid>> CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder, CancellationToken cancellationToken) =>
        sender.Send(new CopyOrder(sourceOrderId, departmentId, branchId, asSubOrder), cancellationToken);

    /// <inheritdoc />
    public Task<Result> DeleteAsync(Guid orderId, uint expectedVersion, CancellationToken cancellationToken) =>
        sender.Send(new DeleteOrder(orderId, expectedVersion), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<Guid>>> MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orderIds);

        // Gewählte Aufträge in ihrer Reihenfolge, je mit ihren Unteraufträgen; jede Id einmal.
        var moved = new List<Guid>(orderIds.Count);
        var seen = new HashSet<Guid>();
        foreach (var orderId in orderIds.Distinct())
        {
            var result = await sender.Send(new MoveOrderToDossier(orderId, targetDossierId), cancellationToken);
            if (result.IsFailed)
            {
                return Result.Fail<IReadOnlyList<Guid>>(result.Errors);
            }

            foreach (var id in result.Value.Prepend(orderId))
            {
                if (seen.Add(id))
                {
                    moved.Add(id);
                }
            }
        }

        return Result.Ok<IReadOnlyList<Guid>>(moved);
    }

    private static DossierOrderSummary ToSummary(OrderSummaryDto order) =>
        new(
            order.Id,
            order.Number,
            order.Title,
            order.Status,
            order.CustomerId,
            order.ParentOrderId,
            order.QuotationId,
            order.Version,
            order.IsDeleted);
}
