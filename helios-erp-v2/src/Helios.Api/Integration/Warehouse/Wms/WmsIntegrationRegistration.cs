using Helios.Api.Integration.Warehouse.Core;
using Helios.Api.Integration.Warehouse.Wms.Core;
using Helios.Api.Integration.Warehouse.Wms.Orders;
using Helios.Api.Integration.Warehouse.Wms.Portal;
using Helios.Api.Integration.Warehouse.Wms.Printing;
using Helios.Api.Integration.Warehouse.Wms.Tracking;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.Wms;

/// <summary>
/// Adapter des WMS im Host (Entwurf «WMS-Kern» 8.2): aufgerufen am Ende von <c>AddHeliosWarehouseIntegration</c>, nach den
/// Adaptern von LK. Nach dem Zusammenführen von WK gemeinsame Datei des Bereichs: die Zeilen der übrigen Pakete
/// (<c>AddWmsOrderAdapters()</c> von WA, <c>AddWarehouseWmsTrackingIntegration()</c> von TRK, Teile 2 bis 5) trägt der
/// Koordinator ein.
/// </summary>
public static class WmsIntegrationRegistration
{
    public static IServiceCollection AddWarehouseWmsIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Einstellungen des WMS (8.2): einmal gelesen und geprüft.
        services.Replace(ServiceDescriptor.Singleton(WmsConfiguration.Read(configuration)));

        // Kern (WK): Katalog-Dekorator.
        services.AddWmsCatalog();

        // Lageraufträge (WA) und Tracking (TRK, Texte der Stufen).
        services.AddWmsOrderAdapters();
        services.AddWarehouseWmsTrackingIntegration();

        // WMS-Welle W6: Druck der Masken (OD), Einstellungen des Scanners (S1), Adapter des Kundenportals (WP2, WP3).
        services.AddWarehouseWmsDeskIntegration(configuration);
        var scanner = configuration.GetSection(WmsScannerSettings.SectionName).Get<WmsScannerSettings>() ?? new WmsScannerSettings();
        scanner.EnvironmentLabel = configuration["Helios:Auth:EnvironmentLabel"] ?? string.Empty;
        services.Replace(ServiceDescriptor.Singleton(scanner));
        services.AddWarehouseWmsPortalIntegration();
        return services;
    }

    /// <summary>
    /// Ersetzt <see cref="IWarehouseItemCatalog"/> durch den Dekorator über dem Adapter des Moduls Artikel (E-1). Ohne
    /// <see cref="IWmsItemReader"/> (Host ohne Lager-Infrastruktur) bleibt der Adapter allein.
    /// </summary>
    public static IServiceCollection AddWmsCatalog(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(ServiceDescriptor.Scoped<IWarehouseItemCatalog>(provider =>
        {
            var inner = ActivatorUtilities.CreateInstance<WarehouseItemCatalogAdapter>(provider);
            var reader = provider.GetService<IWmsItemReader>();
            return reader is null ? inner : new WmsItemCatalogDecorator(inner, reader);
        }));
        return services;
    }
}
