using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Registrierung des Kundenlager-Kerns (Paket KK; Gesamtplan 1.2, 3.2, 3.3): Repositories, Nummernvergabe über
/// den Zähler des Lagerkerns, Lagerorte je Anfrage, Belegung und die Ersatz-Umsetzungen der Ports P-W1 und P-W4.
/// Aufgerufen aus <c>DependencyInjection.AddWarehouseInfrastructure</c> (Zeile im Bericht):
/// <c>services.AddCustomerStorageFoundation();</c>. Braucht den Lagerkern (<c>AddWarehouseStockPersistence</c>:
/// Baum, Belegungen) und den Mietkonto-Kern (<c>AddRentalPersistence</c>). Mehrfacher Aufruf ändert nichts; die
/// Adapter des Hosts ersetzen die Ports (Paket KV).
/// </summary>
public static class CustomerStorageFoundationRegistration
{
    public static IServiceCollection AddCustomerStorageFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ICustomerGoodRepository, CustomerGoodRepository>();
        services.TryAddScoped<IGoodsJournalRepository, GoodsJournalRepository>();
        services.TryAddScoped<ICustomerStoragePositionRepository, CustomerStoragePositionRepository>();

        // Zähler «goods-unique» und «goods-label:…» über den Zähler des Lagerkerns.
        services.TryAddScoped<WarehouseCounterStore>();
        services.TryAddScoped<IGoodsNumberAllocator, GoodsNumberAllocator>();

        services.TryAddScoped<IStorageLocations, StorageLocations>();
        services.TryAddScoped<IOccupancyWriter, OccupancyWriter>();

        // Ersatz-Umsetzungen; die Adapter im Host ersetzen sie.
        services.TryAddScoped<ICustomerStorageOrderDirectory, UnavailableCustomerStorageOrderDirectory>();
        services.TryAddScoped<ICustomerStorageInvoiceLookup, UnavailableCustomerStorageInvoiceLookup>();

        return services;
    }
}
