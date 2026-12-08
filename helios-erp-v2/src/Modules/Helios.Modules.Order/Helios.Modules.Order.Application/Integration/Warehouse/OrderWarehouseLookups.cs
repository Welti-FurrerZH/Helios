using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration.Warehouse;

// Angebote des Auftrags an das Lager, Nachzug zu Lager-Welle W3 (Paket NZ): der Auftrag zu einer
// Auftragsnummer (Lagerjournal mit Auftrags-Nr. ohne Schein-Nr.) und die Etappe zu ihrer Id (Buchung auf
// einen Arbeitsschritt ohne vorgeschlagene Positionen). Wie die übrigen Angebote ohne Route, nur über
// ISender (Adapter WarehouseOrderGatewayAdapter im Host); sie verlangen nur eine Anmeldung (Vertrag M-9)
// und lesen nur.

/// <summary>Auftrag, wie das Lager ihn zum Filtern des Lagerjournals braucht.</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="IsDeleted">Der Auftrag ist gelöscht.</param>
public sealed record WarehouseOrderDto(Guid OrderId, int OrderNumber, bool IsDeleted);

/// <summary>
/// Liest einen gelöschten Auftrag über seine Nummer, auch wenn keine seiner Etappen mehr besteht (das Löschen
/// eines Auftrags in Helios entfernt seine Etappen). Umsetzung in der Infrastruktur über den Teilindex
/// <c>ix_orders_tenant_id_number_deleted</c> (<c>tenant_id, number</c>, nur gelöschte), ohne die Filter des
/// Modells und mit ausdrücklichem Mandanten.
/// </summary>
/// <remarks>
/// Eingetragen in <c>AddOrderWarehouse()</c> (Zeile für den Koordinator im Bericht des Pakets NZ). Solange
/// die Umsetzung fehlt, sucht <see cref="FindWarehouseOrderHandler"/> ersatzweise über die ersten Etappen.
/// </remarks>
public interface IDeletedWarehouseOrderReader
{
    /// <summary>
    /// Der gelöschte Auftrag mit dieser Nummer; tragen mehrere gelöschte dieselbe Nummer, der zuletzt
    /// gelöschte. <c>null</c>, wenn es keinen gibt.
    /// </summary>
    /// <param name="orderNumber">Die Auftragsnummer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<WarehouseOrderDto?> FindDeletedOrderAsync(int orderNumber, CancellationToken cancellationToken = default);
}

/// <summary>
/// Der Auftrag zu einer Auftragsnummer; <c>null</c>, wenn es ihn nicht gibt. Zuerst der nicht gelöschte
/// Auftrag (eindeutiger Index <c>(tenant_id, number)</c> unter nicht gelöschten). Gibt es keinen, ein
/// gelöschter mit dieser Nummer: Das Original sucht mit <c>SELECT TOP 1 … WHERE intOrderNo = …</c> ohne
/// Blick auf «gelöscht» (<c>usp_RPLL_1514_GetWarehouseJournal</c>), und das Lagerjournal zeigt die
/// Bewegungen eines Auftrags auch, nachdem er gelöscht wurde.
/// </summary>
/// <param name="OrderNumber">Die Auftragsnummer.</param>
public sealed record FindWarehouseOrder(int OrderNumber) : IQuery<WarehouseOrderDto?>;

public sealed class FindWarehouseOrderValidator : AbstractValidator<FindWarehouseOrder>
{
    public FindWarehouseOrderValidator() => RuleFor(query => query.OrderNumber).GreaterThan(0);
}

/// <summary>
/// Sucht den gelöschten Auftrag über <see cref="IDeletedWarehouseOrderReader"/> (ein Zugriff über den
/// Teilindex der gelöschten Aufträge). Ist keiner eingetragen, bleibt die Suche über die Etappen 1 bis
/// <see cref="MaxTaskProbe"/> mit <see cref="IOrderWarehouseStore.FindTaskAsync"/>; sie findet einen
/// gelöschten Auftrag nur, solange eine dieser Etappen nicht gelöscht ist (Aufträge aus der Übernahme),
/// nicht aber einen in Helios gelöschten.
/// </summary>
public sealed class FindWarehouseOrderHandler(
    IOrderFeedbackReader reader,
    IOrderWarehouseStore store,
    IEnumerable<IDeletedWarehouseOrderReader> deletedOrders,
    ICurrentUser currentUser)
    : IQueryHandler<FindWarehouseOrder, WarehouseOrderDto?>
{
    /// <summary>
    /// So viele Etappennummern (ab 1) werden ersatzweise für einen gelöschten Auftrag versucht, wenn kein
    /// <see cref="IDeletedWarehouseOrderReader"/> eingetragen ist.
    /// </summary>
    public const int MaxTaskProbe = 3;

    public async Task<Result<WarehouseOrderDto?>> Handle(FindWarehouseOrder query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Index (Mandant, Nummer) unter nicht gelöschten Aufträgen.
        var order = await reader.FindOrderByNumberAsync(query.OrderNumber, cancellationToken);
        if (order is { IsDeleted: false })
        {
            return Result.Ok<WarehouseOrderDto?>(new WarehouseOrderDto(order.Id.Value, order.Number, false));
        }

        // Kein nicht gelöschter Auftrag: der gelöschte mit dieser Nummer, auch ohne Etappen.
        if (deletedOrders.FirstOrDefault() is { } deleted)
        {
            return Result.Ok(await deleted.FindDeletedOrderAsync(query.OrderNumber, cancellationToken));
        }

        // Ersatz ohne eingetragenen Leser: FindTaskAsync liest einen gelöschten Auftrag über eine lebende Etappe.
        for (var taskNumber = 1; taskNumber <= MaxTaskProbe; taskNumber++)
        {
            var task = await store.FindTaskAsync(query.OrderNumber, taskNumber, cancellationToken);
            if (task is not null)
            {
                return Result.Ok<WarehouseOrderDto?>(new WarehouseOrderDto(task.OrderId, task.OrderNumber, task.IsDeleted));
            }
        }

        return Result.Ok<WarehouseOrderDto?>(null);
    }
}

/// <summary>
/// Die nicht gelöschte Etappe zu ihrer Id, auch zu einem gelöschten Auftrag (dann <c>IsDeleted</c>);
/// <c>null</c>, wenn es sie nicht gibt. Das Lager prüft damit, ob der Auftrag einer Buchungszeile zum
/// Arbeitsschritt gehört.
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record GetWarehouseTask(Guid TaskId) : IQuery<WarehouseTaskDto?>;

public sealed class GetWarehouseTaskValidator : AbstractValidator<GetWarehouseTask>
{
    public GetWarehouseTaskValidator() => RuleFor(query => query.TaskId).NotEmpty();
}

public sealed class GetWarehouseTaskHandler(IOrderWarehouseStore store, ICurrentUser currentUser)
    : IQueryHandler<GetWarehouseTask, WarehouseTaskDto?>
{
    public async Task<Result<WarehouseTaskDto?>> Handle(GetWarehouseTask query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.GetTaskAsync(query.TaskId, cancellationToken));
    }
}
