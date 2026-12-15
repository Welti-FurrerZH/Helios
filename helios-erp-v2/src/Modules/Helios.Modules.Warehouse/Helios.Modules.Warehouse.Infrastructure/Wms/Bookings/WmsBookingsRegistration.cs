using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Bookings;

/// <summary>
/// Registrierung des Buchungsdienstes (Paket WB): <see cref="IWmsBookingEngine"/> und die Lesesicht. Befehle und
/// Abfragen findet MediatR in der Anwendungsschicht; Repositories, Leser und Einstellungen des WMS registriert
/// <c>AddWmsFoundation()</c> (WK, auch <c>WmsSettings</c> als Singleton), den Buchungsweg <c>AddWarehouseBookings()</c> (LB), das Tracking-Journal TRK.
/// </summary>
public static class WmsBookingsRegistration
{
    public static IServiceCollection AddWmsBookings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IWmsBookingEngine, WmsBookingEngine>();
        services.TryAddScoped<IWmsBookingReadStore, WmsBookingReadStore>();
        return services;
    }
}
