using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.DeskBookings;

/// <summary>Registrierung der Handbuchung der Kundenartikel (Entwurf «WMS-Kern» 8.2, 8.9; Paket WH).</summary>
public static class WmsDeskBookingsRegistration
{
    /// <summary>
    /// Leser der Handbuchung und die zwei vorgeschalteten Schritte vor <see cref="BookStock"/> (WR-98) und
    /// <see cref="BookInventoryCorrections"/> (VW-5). Die Schritte sind geschlossene Pipeline-Schritte für genau diese
    /// Befehle; MediatR findet sie beim Durchsuchen der Assemblies nicht, deshalb stehen sie hier – einmal. Hinter
    /// <c>AddSharedApplication</c> registriert, laufen sie innen: nach der Prüfung der Form, unmittelbar vor dem Handler.
    /// </summary>
    public static IServiceCollection AddWmsDeskBookings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IWmsDeskReader, WmsDeskReader>();
        services.TryAddScoped<IWmsDeskLocations, WmsDeskLocations>();
        services.TryAddEnumerable(
            ServiceDescriptor.Transient<IPipelineBehavior<BookStock, Result<StockBookingResult>>, BookStockWmsItemGuard>());
        services.TryAddEnumerable(
            ServiceDescriptor.Transient<IPipelineBehavior<BookInventoryCorrections, Result<StockBookingResult>>, BookInventoryWmsItemGuard>());
        return services;
    }
}
