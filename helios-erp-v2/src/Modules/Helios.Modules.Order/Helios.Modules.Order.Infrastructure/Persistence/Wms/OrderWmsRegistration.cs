using Helios.Modules.Order.Application.Integration.Wms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Infrastructure.Persistence.Wms;

/// <summary>
/// Registrierung des Datenzugriffs der Angebote an das WMS (WMS-Kern 6.4; Paket WA der Welle W5).
/// Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der Zusammenführung):
/// <c>services.AddOrderWms();</c>
/// </summary>
/// <remarks>
/// Die Angebote selbst (<c>Integration/Wms/OrderWmsOffers.cs</c>) findet MediatR in der Anwendungsschicht
/// von selbst. Neu ist die Tabelle <c>order_warehouse_requests</c>
/// (<see cref="OrderWarehouseRequestConfiguration"/>); sie kommt mit der Migration des Koordinators
/// (<c>OrderWarehouseRequests</c>).
/// </remarks>
public static class OrderWmsRegistration
{
    /// <summary>
    /// Trägt den Datenzugriff ein (<see cref="IOrderWmsStore"/>) und die Ersatz-Umsetzung des Ports
    /// <see cref="IOrderWmsHeadSync"/> (der Host ersetzt sie durch seinen Adapter, Paket WAK).
    /// </summary>
    /// <param name="services">Die Service-Collection.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddOrderWms(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderWmsStore, OrderWmsStore>();
        services.TryAddScoped<IOrderWmsHeadSync, UnavailableOrderWmsHeadSync>();

        return services;
    }
}
