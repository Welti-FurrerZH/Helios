using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Adapter des Kundenportals im Host (Paket WP2; Entwurf «Kundenportal» 6.3, 8.3). Aufgerufen aus
/// <c>WmsIntegrationRegistration.AddWarehouseWmsIntegration</c> (Zeile im Bericht):
/// <c>services.AddWarehouseWmsPortalIntegration();</c>. Ersetzt die Ersatz-Umsetzungen von WP1; mehrfacher Aufruf ändert
/// nichts.
/// </summary>
public static class WmsPortalIntegrationRegistration
{
    public static IServiceCollection AddWarehouseWmsPortalIntegration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(ServiceDescriptor.Scoped<IPortalTypeDirectory, PortalTypeDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IPortalStaffDirectory, PortalStaffDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IPortalCountryDirectory, PortalCountryDirectoryAdapter>());
        return services;
    }
}
