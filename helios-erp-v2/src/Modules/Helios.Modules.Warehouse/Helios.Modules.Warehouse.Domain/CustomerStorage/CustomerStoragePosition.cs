using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage;

/// <summary>
/// Zuordnung Lagermiete-Position des Auftrags → Mietkonto-Zeile (Tabelle
/// <c>warehouse.customer_storage_positions</c>; Entwurf Kundenlager 3.6, R-KL-12). Je Position höchstens eine
/// nicht gelöschte Zuordnung (<c>usp_CUST_InitRentAccountCustWarehouse.sql:400</c>).
/// </summary>
public sealed class CustomerStoragePosition : AuditableEntity<CustomerStoragePositionId>
{
    private CustomerStoragePosition(CustomerStoragePositionId id)
        : base(id)
    {
    }

    private CustomerStoragePosition()
    {
    }

    /// <summary>Auftragsposition der Art «Lagermiete».</summary>
    public Guid PositionId { get; private set; }

    /// <summary>Auftrag der Position.</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Mietkonto-Zeile (Art 2).</summary>
    public RentAccountLineId LineId { get; private set; }

    /// <summary>Neue Zuordnung (R-KL-12, Übernahme Schritt 2).</summary>
    public static CustomerStoragePosition Link(Guid positionId, Guid orderId, RentAccountLineId lineId)
    {
        if (positionId == Guid.Empty || orderId == Guid.Empty || lineId.IsEmpty)
        {
            throw new ArgumentException("Position, Auftrag und Mietkonto-Zeile sind Pflicht.", nameof(positionId));
        }

        return new CustomerStoragePosition(CustomerStoragePositionId.New())
        {
            PositionId = positionId,
            OrderId = orderId,
            LineId = lineId,
        };
    }
}
