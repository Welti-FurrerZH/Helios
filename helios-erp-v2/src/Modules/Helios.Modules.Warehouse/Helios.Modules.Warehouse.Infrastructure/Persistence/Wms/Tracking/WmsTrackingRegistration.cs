using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;

/// <summary>
/// Registrierung der Tracking-Grundlage (Paket TRK; Entwurf «WMS-Tracking» 8.2): Repository, Grundstufen-Journal, Leser und
/// die Ersatz-Umsetzung des Ports der Stufentexte. Aufgerufen aus <c>DependencyInjection.AddWarehouseInfrastructure</c>
/// (Zeile im Bericht): <c>services.AddWmsTrackingFoundation();</c>. Mehrfacher Aufruf ändert nichts; der Adapter des
/// Hosts ersetzt den Port (<c>AddWarehouseWmsTrackingIntegration</c>).
/// </summary>
public static class WmsTrackingRegistration
{
    public static IServiceCollection AddWmsTrackingFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IWmsTrackingRepository, WmsTrackingRepository>();
        services.TryAddScoped<IWmsTrackingJournal, WmsTrackingJournal>();
        services.TryAddScoped<IWmsTrackingReader, WmsTrackingReader>();

        // Ersatz-Umsetzung; der Adapter im Host ersetzt sie.
        services.TryAddScoped<IWmsTrackingStageTexts, UnavailableWmsTrackingStageTexts>();
        return services;
    }
}
