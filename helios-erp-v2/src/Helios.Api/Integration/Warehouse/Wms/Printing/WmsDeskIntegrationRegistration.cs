using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.Wms.Printing;

/// <summary>Anschluss des WMS-Drucks im Host (Paket OD): Einstellungen und Port P-WD1 zum Auftrag.</summary>
public static class WmsDeskIntegrationRegistration
{
    /// <summary>
    /// Ersetzt die Vorgaben der Einstellungen durch die gelesenen (einmal beim Start geprüft) und die Ersatz-Umsetzung von
    /// <see cref="IWmsTaskPaperSource"/> durch den Adapter zum Auftrag.
    /// </summary>
    public static IServiceCollection AddWarehouseWmsDeskIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Replace(ServiceDescriptor.Singleton(WmsDeskConfiguration.Read(configuration)));
        services.Replace(ServiceDescriptor.Scoped<IWmsTaskPaperSource, WmsTaskPaperSourceAdapter>());
        return services;
    }
}
