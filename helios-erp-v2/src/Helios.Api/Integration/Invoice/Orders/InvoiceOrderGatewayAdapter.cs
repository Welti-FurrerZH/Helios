using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Orders;
using MediatR;

namespace Helios.Api.Integration.Invoice.Orders;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceOrderGateway"/> (P-R1, Rechnung → Auftrag; Entwurf Rechnung
/// 6.1, 6.4): fragt das Modul Aufträge nur über dessen Angebote an die Rechnung und übersetzt die
/// Datensätze. Eine Fachregel enthält er nicht: Was fakturierbar ist (R-11), welche Position eine
/// Rechnung aufnehmen darf und wie der Kopf folgt (R-73), entscheidet der Auftrag.
/// </summary>
/// <remarks>
/// <para>
/// Die Untergrenzen der Fakturierbarkeit stammen aus den Einstellungen der Rechnung
/// (<see cref="InvoiceSettings.SalesBillableFromStatus"/>, <see cref="InvoiceSettings.RentBillableFromStatus"/>)
/// und gehen unverändert an den Auftrag.
/// </para>
/// <para>
/// Listen mit mehr als 200 Ids werden aufgeteilt (Vertrag K-6). Jeder Schreibaufruf ist wiederholbar;
/// scheitert ein Paket, bricht der Adapter ab und reicht den Fehler unverändert durch. Die Rechnung
/// wiederholt dann den ganzen Aufruf. Ein Versionskonflikt im Auftrag wird zum Fehler
/// (<see cref="InvoiceOrderCommands"/>).
/// </para>
/// <para>
/// Abfragen ohne <c>Result</c> im Port brechen bei einem Fehler mit einer Ausnahme ab, statt still
/// «nichts gefunden» zu liefern.
/// </para>
/// </remarks>
internal sealed class InvoiceOrderGatewayAdapter(ISender sender, InvoiceSettings settings) : IInvoiceOrderGateway
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    private BillingThresholds Thresholds => new(settings.SalesBillableFromStatus, settings.RentBillableFromStatus);

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BillableTask>>> ListBillableTasksAsync(
        Guid dossierId,
        Guid? orderId,
        Guid? forInvoiceId,
        CancellationToken cancellationToken)
    {
        var tasks = await sender.Send(new ListBillableTasks(dossierId, orderId, forInvoiceId, Thresholds), cancellationToken);
        if (tasks.IsFailed)
        {
            return Result.Fail<IReadOnlyList<BillableTask>>(tasks.Errors);
        }

        IReadOnlyList<BillableTask> result = tasks.Value
            .Select(task => new BillableTask(task.TaskId, task.OrderId, task.OrderNumber, task.TaskNumber, task.DateFrom, task.Kinds, task.IsOnThisInvoice))
            .ToList();
        return Result.Ok(result);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BillablePosition>>> GetBillablePositionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken)
    {
        var result = new List<BillablePosition>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(taskIds))
        {
            var positions = await sender.Send(new ListBillablePositions(chunk, forInvoiceId, Thresholds), cancellationToken);
            if (positions.IsFailed)
            {
                return Result.Fail<IReadOnlyList<BillablePosition>>(positions.Errors);
            }

            result.AddRange(positions.Value.Select(ToPosition));
        }

        return Result.Ok<IReadOnlyList<BillablePosition>>(result);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoicingOrderHeader>> GetOrderHeadersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var result = new List<InvoicingOrderHeader>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(orderIds))
        {
            var headers = await sender.Send(new GetOrderInvoicingHeaders(chunk), cancellationToken);
            if (headers.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(GetOrderInvoicingHeaders), headers);
            }

            result.AddRange(headers.Value.Select(ToHeader));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Result> SyncAsync(
        Guid invoiceId,
        IReadOnlyCollection<Guid> reserve,
        IReadOnlyCollection<Guid> release,
        int status,
        CancellationToken cancellationToken)
    {
        var reserveChunks = InvoiceIntegrationIds.Chunks(reserve).ToList();
        var releaseChunks = InvoiceIntegrationIds.Chunks(release).ToList();
        for (var index = 0; index < Math.Max(reserveChunks.Count, releaseChunks.Count); index++)
        {
            var result = await InvoiceOrderCommands.SendAsync(
                sender,
                new SyncInvoicePositions(
                    invoiceId,
                    index < reserveChunks.Count ? reserveChunks[index] : [],
                    index < releaseChunks.Count ? releaseChunks[index] : [],
                    status),
                nameof(SyncInvoicePositions),
                cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public async Task<Result> MarkInvoicedAsync(IReadOnlyCollection<Guid> positionIds, Guid invoiceId, int status, CancellationToken cancellationToken)
    {
        foreach (var chunk in InvoiceIntegrationIds.Chunks(positionIds))
        {
            var command = new MarkInvoiced(chunk, invoiceId, status) { SkipMissing = true };
            var result = await InvoiceOrderCommands.SendAsync(sender, command, nameof(MarkInvoiced), cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public Task<Result> ReleaseAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        InvoiceOrderCommands.SendAsync(sender, new ReleaseInvoicePositions(invoiceId), nameof(ReleaseInvoicePositions), cancellationToken);

    /// <inheritdoc />
    public async Task<Result> ReleaseCreditedAsync(Guid sourceInvoiceId, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        foreach (var chunk in InvoiceIntegrationIds.Chunks(positionIds))
        {
            var command = new SyncInvoicePositions(sourceInvoiceId, [], chunk, InvoiceStatus.Draft) { ReleaseInvoiced = true };
            var result = await InvoiceOrderCommands.SendAsync(sender, command, nameof(SyncInvoicePositions), cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<InvoicePositionLink>>> ListInvoicePositionsAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var links = await sender.Send(new ListInvoicePositions(invoiceId), cancellationToken);
        return links.IsFailed
            ? Result.Fail<IReadOnlyList<InvoicePositionLink>>(links.Errors)
            : Result.Ok<IReadOnlyList<InvoicePositionLink>>([.. links.Value.Select(link => new InvoicePositionLink(link.PositionId, link.Status, link.ModifiedAt))]);
    }

    /// <inheritdoc />
    public async Task<Result<InvoiceOrderScope>> CheckScopeAsync(
        Guid dossierId,
        IReadOnlyCollection<Guid> taskIds,
        IReadOnlyCollection<Guid> positionIds,
        CancellationToken cancellationToken)
    {
        var tasks = InvoiceIntegrationIds.Chunks(taskIds).ToList();
        var positions = InvoiceIntegrationIds.Chunks(positionIds).ToList();
        var foreignTasks = new List<Guid>();
        var foreignPositions = new List<Guid>();
        for (var index = 0; index < Math.Max(tasks.Count, positions.Count); index++)
        {
            var scope = await sender.Send(
                new CheckInvoicingScope(dossierId, index < tasks.Count ? tasks[index] : [], index < positions.Count ? positions[index] : []),
                cancellationToken);
            if (scope.IsFailed)
            {
                return Result.Fail<InvoiceOrderScope>(scope.Errors);
            }

            foreignTasks.AddRange(scope.Value.ForeignTaskIds);
            foreignPositions.AddRange(scope.Value.ForeignPositionIds);
        }

        return Result.Ok(new InvoiceOrderScope(foreignTasks, foreignPositions));
    }

    /// <inheritdoc />
    public async Task<Result> MarkClosedAsync(IReadOnlyCollection<Guid> taskIds, Guid invoiceId, CancellationToken cancellationToken)
    {
        foreach (var chunk in InvoiceIntegrationIds.Chunks(taskIds))
        {
            var result = await InvoiceOrderCommands.SendAsync(sender, new MarkTasksAsInvoiced(chunk, invoiceId), nameof(MarkTasksAsInvoiced), cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(CancellationToken cancellationToken) =>
        DraftReferencesAsync(new ListDraftInvoiceReferences(), cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        DraftReferencesAsync(new ListDraftInvoiceReferences { ModifiedBefore = modifiedBefore }, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> FindDossierIdsAsync(InvoiceOrderCriteria criteria, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var orderCriteria = new OrderDossierCriteria(
            OrderNumberFrom: null,
            OrderNumberTo: null,
            OrderTitle: null,
            TaskDateFrom: null,
            TaskDateTo: null,
            criteria.CustomerReference,
            criteria.VolumeM3,
            criteria.CarrierType,
            criteria.EtsCity,
            criteria.EtaCity,
            criteria.LoadingCity,
            criteria.UnloadingCity);

        var found = await sender.Send(new FindDossierIdsByOrderCriteria(orderCriteria, limit), cancellationToken);
        if (found.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(FindDossierIdsByOrderCriteria), found);
        }

        // Der Auftrag liefert «Limit + 1», damit sein Aufrufer «mehr» erkennt; der Port verspricht höchstens «Limit».
        return found.Value.Count > limit ? found.Value.Take(limit).ToList() : found.Value;
    }

    private async Task<IReadOnlyList<Guid>> DraftReferencesAsync(ListDraftInvoiceReferences query, CancellationToken cancellationToken)
    {
        var references = await sender.Send(query, cancellationToken);
        return references.IsFailed
            ? throw InvoiceIntegrationFailure.Of(nameof(ListDraftInvoiceReferences), references)
            : references.Value;
    }

    private static BillablePosition ToPosition(BillablePositionDto position) =>
        new(
            position.PositionId,
            position.OrderId,
            position.OrderNumber,
            position.TaskId,
            position.TaskNumber,
            position.TaskDateFrom,
            position.ItemId,
            position.ItemNumber,
            position.UnitNumber,
            position.Kind,
            position.IsDiscountAllowed,
            position.IsFlatPrice,
            position.Quantity,
            position.DeliveredQuantity,
            position.Factor,
            position.UnitPrice,
            position.UnitPriceForeign,
            position.DiscountPercent,
            position.Status,
            position.InvoiceId);

    private static InvoicingOrderHeader ToHeader(OrderInvoicingHeaderDto header) =>
        new(
            header.OrderId,
            header.Number,
            header.DossierId,
            header.ParentOrderId,
            header.SourceOrderId,
            header.CustomerId,
            header.CustomerReference,
            header.PaymentTermNumber,
            header.DeliveryTypeNumber,
            header.PriceListId,
            header.CurrencyId,
            header.ExchangeRate,
            header.DiscountPercent,
            header.Discount2Percent,
            header.Discount3Percent,
            header.Discount4Percent,
            header.IsFlatRate,
            header.FlatTotal,
            header.FlatTotalForeign,
            header.IsDeleted);
}
