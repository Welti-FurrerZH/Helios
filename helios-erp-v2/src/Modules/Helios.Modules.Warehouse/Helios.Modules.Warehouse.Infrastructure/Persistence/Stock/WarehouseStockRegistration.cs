using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Stock;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

/// <summary>Registrierung des Lagerkerns (Gesamtplan 1.2, Paket LK).</summary>
public static class WarehouseStockRegistration
{
    /// <summary>
    /// Repositories, Leser und Zähler des Lagerkerns, die Vorgaben der Einstellungen und die
    /// Ersatz-Umsetzungen der fünf Ports in <c>…Application/Common/Ports/</c>. Mehrfacher Aufruf ändert
    /// nichts; die Adapter des Hosts ersetzen die Ports danach (<c>AddHeliosWarehouseIntegration</c>).
    /// </summary>
    public static IServiceCollection AddWarehouseStockPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IStorageLocationRepository, StorageLocationRepository>();
        services.TryAddScoped<IWarehouseTreeReader, WarehouseTreeReader>();
        services.TryAddScoped<IStockRepository, StockRepository>();
        services.TryAddScoped<IStockJournalReader, StockJournalReader>();
        services.TryAddScoped<IInventoryRunRepository, InventoryRunRepository>();
        services.TryAddScoped<ILocationOccupancyRepository, LocationOccupancyRepository>();
        services.TryAddScoped<WarehouseCounterStore>();
        services.TryAddScoped<IWarehouseCounter, WarehouseInventoryCounter>();

        services.TryAddSingleton(WarehouseSettings.Default);

        services.TryAddScoped<IWarehouseNames, UnavailableWarehouseNames>();
        services.TryAddScoped<IWarehouseItemCatalog, UnavailableWarehouseItemCatalog>();
        services.TryAddScoped<IWarehousePrintLayoutSource, UnavailableWarehousePrintLayoutSource>();
        services.TryAddScoped<IWarehouseOrderGateway, UnavailableWarehouseOrderGateway>();
        services.TryAddScoped<IWarehouseDemandSource, UnavailableWarehouseDemandSource>();

        return services;
    }
}
