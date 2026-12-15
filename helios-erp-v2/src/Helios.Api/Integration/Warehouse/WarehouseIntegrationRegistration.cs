using Helios.Api.Integration.Warehouse.Core;
using Helios.Api.Integration.Warehouse.CustomerStorage;
using Helios.Api.Integration.Warehouse.Orders;
using Helios.Api.Integration.Warehouse.Printing;
using Helios.Api.Integration.Warehouse.Rental;
using Helios.Api.Integration.Warehouse.Wms;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse;

/// <summary>
/// Adapter des Moduls Lager im Host (Gesamtplan 1.2, G-W17): eine Datei, ein Eintrag in
/// <c>IntegrationRegistration.cs</c>. Die Bereiche tragen ihre Registrierung aus ihrem Unterordner bei.
/// </summary>
public static class WarehouseIntegrationRegistration
{
    public static IServiceCollection AddHeliosWarehouseIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Einstellungen des Lagers (Entwurf «Lager» 8.3): einmal gelesen und geprüft.
        services.Replace(ServiceDescriptor.Singleton(WarehouseConfiguration.Read(configuration)));

        // Modulweite Ports (Gesamtplan 3.1, Paket LK; Integration/Warehouse/Core/).
        services.Replace(ServiceDescriptor.Scoped<IWarehouseNames, WarehouseNamesAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IWarehouseItemCatalog, WarehouseItemCatalogAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IWarehousePrintLayoutSource, WarehousePrintLayoutSourceAdapter>());

        // Lagerbuchungen (Orders/, Paket LB: P-L1) und Lagerdruck (Printing/, Paket LD: P-L5).
        services.Replace(ServiceDescriptor.Scoped<IWarehouseOrderGateway, WarehouseOrderGatewayAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IWarehouseDemandSource, WarehouseDemandSourceAdapter>());

        // Mietkonto (Rental/, Paket MV).
        services.AddWarehouseRentalIntegration(configuration);

        // Kundenlager (CustomerStorage/, Paket KV: P-W1, P-W4).
        services.AddWarehouseCustomerStorageIntegration();

        // WMS (Wms/, Welle W5): nach dem Katalog-Adapter, weil der Dekorator IWarehouseItemCatalog ersetzt.
        services.AddWarehouseWmsIntegration(configuration);
        return services;
    }
}
