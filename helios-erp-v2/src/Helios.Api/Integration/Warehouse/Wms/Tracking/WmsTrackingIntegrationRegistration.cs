using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.Wms.Tracking;

/// <summary>
/// Adapter des Trackings im Host (Paket TRK; Entwurf «WMS-Tracking» 8.2). Aufgerufen aus
/// <c>WmsIntegrationRegistration.AddWarehouseWmsIntegration</c> (Zeile im Bericht):
/// <c>services.AddWarehouseWmsTrackingIntegration();</c>. Mehrfacher Aufruf ändert nichts.
/// </summary>
public static class WmsTrackingIntegrationRegistration
{
    public static IServiceCollection AddWarehouseWmsTrackingIntegration(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(ServiceDescriptor.Scoped<IWmsTrackingStageTexts, WmsTrackingStageTextsAdapter>());
        return services;
    }
}
