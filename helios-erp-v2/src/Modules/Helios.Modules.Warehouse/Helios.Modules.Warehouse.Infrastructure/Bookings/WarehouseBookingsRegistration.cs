using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Bookings;

/// <summary>
/// Registrierung der Lagerbuchungen (Paket LB): Buchungsweg, Blick auf den Kontext, Warteschlange und
/// Hintergrunddienst des Abgleichs. Befehle und Abfragen findet MediatR in der Anwendungsschicht; P-L1 ersetzt der Host
/// (<c>WarehouseOrderGatewayAdapter</c>), <c>IBackgroundRunner</c> kommt vom Host.
/// </summary>
public static class WarehouseBookingsRegistration
{
    public static IServiceCollection AddWarehouseBookings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Scoped<IStockBookingService, StockBookingService>());
        services.TryAddScoped<IStockBookingSession, StockBookingSession>();
        services.TryAddScoped<IStockSyncQueue, StockSyncQueue>();
        services.AddHostedService<WarehouseSyncWorker>();
        return services;
    }
}
