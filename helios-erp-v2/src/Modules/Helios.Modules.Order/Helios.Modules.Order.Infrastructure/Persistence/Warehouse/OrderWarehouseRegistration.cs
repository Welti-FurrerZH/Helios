using Helios.Modules.Order.Application.Integration.Warehouse;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure.Persistence.Warehouse;

/// <summary>
/// Registrierung des Datenzugriffs der Angebote an das Lager (Lager-Welle W2, Paket LZ; Entwurf Lager
/// 6.4, VL-2). Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der Zusammenführung):
/// <c>services.AddOrderWarehouse();</c>
/// </summary>
/// <remarks>
/// Die Angebote selbst (<c>Integration/Warehouse/OrderWarehouseOffers.cs</c>) findet MediatR in der
/// Anwendungsschicht von selbst. Neu sind die Tabelle <c>order_warehouse_deliveries</c>
/// (<see cref="OrderWarehouseDeliveryConfiguration"/>) und der Teilindex
/// <see cref="ReadyForWarehouseIndexName"/> auf <c>order_positions</c> (Zeile in
/// <c>OrderTaskConfigurations</c>); beide kommen mit der Migration des Koordinators.
/// </remarks>
public static class OrderWarehouseRegistration
{
    /// <summary>Name des Teilindex der auszulagernden Positionen (Liste R-L27).</summary>
    public const string ReadyForWarehouseIndexName = "ix_order_positions_ready_for_warehouse";

    /// <summary>Bedingung des Teilindex: Status 20 («bereit»), nicht gelöscht.</summary>
    public const string ReadyForWarehouseIndexFilter = "status = 20 AND is_deleted = false";

    /// <summary>Trägt den Datenzugriff ein (<see cref="IOrderWarehouseStore"/>).</summary>
    /// <param name="services">Die Service-Collection.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddOrderWarehouse(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderWarehouseStore, OrderWarehouseStore>();
        services.AddScoped<IDeletedWarehouseOrderReader, OrderWarehouseStore>();

        return services;
    }
}
