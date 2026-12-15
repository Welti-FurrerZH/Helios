using System.Diagnostics.CodeAnalysis;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Wms;

/// <summary>Identität einer Anlage-Anfrage des WMS (Tabelle <c>orders.order_warehouse_requests</c>).</summary>
public readonly record struct OrderWarehouseRequestId(Guid Value) : IGuidStronglyTypedId<OrderWarehouseRequestId>
{
    public static OrderWarehouseRequestId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderWarehouseRequestId New() => new(Guid.CreateVersion7());

    public static OrderWarehouseRequestId From(Guid value) => new(value);

    public static OrderWarehouseRequestId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderWarehouseRequestId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderWarehouseRequestId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Ein Lagerauftrag, den das WMS über <c>CreateWarehouseOrder</c> angelegt hat (WMS-Kern 6.4, WR-56):
/// je Mandant und Anfrage (<see cref="RequestId"/>) eine Zeile mit dem entstandenen Auftrag und seiner
/// Etappe 1. Die Zeile macht die Anlage wiederholbar (Vertrag S-3): Eine zweite Anfrage mit derselben
/// Id legt keinen zweiten Auftrag an, sondern meldet den ersten.
/// </summary>
/// <remarks>
/// Neu im Nachbau. Das Original legt den Auftrag aus der Schnellerfassung in einer Datenbank und den
/// WMS-Teil in einer zweiten ohne gemeinsame Transaktion an und verschluckt Ausnahmen
/// (<c>BLW/clsWMS.cs:489-529</c>, F-WK-21). Die Zeile wird nie geändert oder gelöscht; den Zeitpunkt der
/// Anlage hält <c>created_at</c> der Basisklasse fest.
/// </remarks>
public sealed class OrderWarehouseRequest : AuditableEntity<OrderWarehouseRequestId>
{
    private OrderWarehouseRequest(OrderWarehouseRequestId id)
        : base(id)
    {
    }

    private OrderWarehouseRequest()
    {
    }

    /// <summary>Die Anfrage des WMS (dort <c>wms_orders.request_id</c>).</summary>
    public Guid RequestId { get; private set; }

    /// <summary>Der angelegte Auftrag.</summary>
    public OrderEntryId OrderId { get; private set; }

    /// <summary>Seine Etappe 1.</summary>
    public OrderTaskId TaskId { get; private set; }

    /// <summary>Hält die Anlage eines Lagerauftrags fest.</summary>
    /// <param name="id">Id der Zeile.</param>
    /// <param name="requestId">Die Anfrage des WMS, nicht leer.</param>
    /// <param name="orderId">Der angelegte Auftrag.</param>
    /// <param name="taskId">Seine Etappe 1.</param>
    public static OrderWarehouseRequest Record(
        OrderWarehouseRequestId id,
        Guid requestId,
        OrderEntryId orderId,
        OrderTaskId taskId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Anfrage darf nicht leer sein.", nameof(id));
        }

        if (requestId == Guid.Empty)
        {
            throw new ArgumentException("Die Anfrage des WMS darf nicht leer sein.", nameof(requestId));
        }

        if (orderId.IsEmpty || taskId.IsEmpty)
        {
            throw new ArgumentException("Die Anfrage braucht einen Auftrag und eine Etappe.", nameof(taskId));
        }

        return new OrderWarehouseRequest(id)
        {
            RequestId = requestId,
            OrderId = orderId,
            TaskId = taskId,
        };
    }
}
