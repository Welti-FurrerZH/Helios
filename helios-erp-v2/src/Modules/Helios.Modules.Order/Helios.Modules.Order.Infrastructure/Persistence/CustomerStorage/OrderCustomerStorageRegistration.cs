using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Registrierung des Datenzugriffs der Abfragen für das Kundenlager (Lager-Welle W2, Paket LZ; Entwurf
/// Kundenlager 6.2, 8.3). Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der
/// Zusammenführung): <c>services.AddOrderCustomerStorage();</c>
/// </summary>
/// <remarks>
/// Die Abfragen selbst (<c>Integration/CustomerStorage/StorageRentOrderQueries.cs</c>) findet MediatR in
/// der Anwendungsschicht von selbst. Neu ist nur der Teilindex <see cref="WarehouseRentIndexName"/> auf
/// <c>order_positions</c> (Zeile in <c>OrderTaskConfigurations</c>, Migration des Koordinators).
/// </remarks>
public static class OrderCustomerStorageRegistration
{
    /// <summary>Name des Teilindex der Lagermiete-Positionen je Auftrag (Entwurf Kundenlager 6.2).</summary>
    public const string WarehouseRentIndexName = "ix_order_positions_warehouse_rent";

    /// <summary>Bedingung des Teilindex: Lagermiete, nicht gelöscht.</summary>
    public const string WarehouseRentIndexFilter = "is_warehouse_rent AND NOT is_deleted";

    /// <summary>Trägt den Datenzugriff ein (<see cref="IOrderCustomerStorageStore"/>).</summary>
    /// <param name="services">Die Service-Collection.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddOrderCustomerStorage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderCustomerStorageStore, OrderCustomerStorageStore>();

        return services;
    }
}
