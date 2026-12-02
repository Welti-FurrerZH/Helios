using System.Diagnostics.CodeAnalysis;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Warehouse;

/// <summary>Identität einer vom Lager nachgemeldeten Lieferung (Tabelle <c>orders.order_warehouse_deliveries</c>).</summary>
public readonly record struct OrderWarehouseDeliveryId(Guid Value) : IGuidStronglyTypedId<OrderWarehouseDeliveryId>
{
    public static OrderWarehouseDeliveryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OrderWarehouseDeliveryId New() => new(Guid.CreateVersion7());

    public static OrderWarehouseDeliveryId From(Guid value) => new(value);

    public static OrderWarehouseDeliveryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OrderWarehouseDeliveryId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new OrderWarehouseDeliveryId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Eine Bewegung des Lagers, die der Auftrag an einer Position angewendet hat (Entwurf Lager 6.4,
/// VL-2; <c>RecordWarehouseDeliveries</c>). Die Zeile macht die Nachmeldung wiederholbar: Eine schon
/// erfasste Bewegung (<see cref="MovementId"/>, je Mandant eindeutig) wirkt kein zweites Mal.
/// </summary>
/// <remarks>
/// Neu im Nachbau; das Original schreibt Bestand und Position in derselben Prozedur
/// (<c>usp_WARE_SaveSimpleRemoval.sql</c>, <c>usp_WARE_SaveSimpleStorage.sql</c>) und kennt keine
/// Wiederholung. Die Zeile wird nie geändert oder gelöscht.
/// </remarks>
public sealed class OrderWarehouseDelivery : AuditableEntity<OrderWarehouseDeliveryId>
{
    /// <summary>Gesamtstellen der Menge (<c>decimal(12,2)</c>, Entwurf Lager 6.4).</summary>
    public const int QuantityPrecision = 12;

    /// <summary>Nachkommastellen der Menge.</summary>
    public const int QuantityScale = 2;

    /// <summary>Grösster Betrag der Menge.</summary>
    public const decimal QuantityMax = 9_999_999_999.99m;

    private OrderWarehouseDelivery(OrderWarehouseDeliveryId id)
        : base(id)
    {
    }

    private OrderWarehouseDelivery()
    {
    }

    /// <summary>Die Bewegung des Lagers.</summary>
    public Guid MovementId { get; private set; }

    /// <summary>Die Position, an der die Bewegung wirkte (bei Ersatz nach R-L30 die neue Position).</summary>
    public OrderPositionId PositionId { get; private set; }

    /// <summary>Wirksame Änderung der gelieferten Menge (negativ bei der Rücknahme; 0, wenn nichts mehr abzuziehen war).</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Zeitpunkt der Anwendung.</summary>
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>Hält eine angewendete Bewegung fest.</summary>
    /// <param name="id">Id der Zeile.</param>
    /// <param name="movementId">Die Bewegung des Lagers, nicht leer.</param>
    /// <param name="positionId">Die Position, an der sie wirkte.</param>
    /// <param name="quantity">Wirksame Änderung der gelieferten Menge.</param>
    /// <param name="recordedAt">Zeitpunkt der Anwendung.</param>
    public static OrderWarehouseDelivery Record(
        OrderWarehouseDeliveryId id,
        Guid movementId,
        OrderPositionId positionId,
        decimal quantity,
        DateTimeOffset recordedAt)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Lieferung darf nicht leer sein.", nameof(id));
        }

        if (movementId == Guid.Empty)
        {
            throw new ArgumentException("Die Bewegung darf nicht leer sein.", nameof(movementId));
        }

        if (positionId.IsEmpty)
        {
            throw new ArgumentException("Die Position darf nicht leer sein.", nameof(positionId));
        }

        return new OrderWarehouseDelivery(id)
        {
            MovementId = movementId,
            PositionId = positionId,
            Quantity = OrderValues.Number(quantity, QuantityScale, QuantityMax, "order.warehouse.delivery_quantity_invalid", "Die Menge der Lieferung"),
            RecordedAt = recordedAt,
        };
    }
}
