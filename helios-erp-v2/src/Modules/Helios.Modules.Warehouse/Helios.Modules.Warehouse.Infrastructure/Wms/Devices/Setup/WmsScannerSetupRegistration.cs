using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Devices.Setup;

/// <summary>Registrierung der Verwaltung der Handscanner (Paket S5; Entwurf «Scanner-App» 8.6).</summary>
public static class WmsScannerSetupRegistration
{
    /// <summary>
    /// Leser der gesperrten Etappen ohne Scanliste (<see cref="IScannerSetupReader"/>). Aufgerufen aus
    /// <c>DependencyInjection.AddWarehouseInfrastructure</c> nach <c>services.AddWmsScannerFoundation();</c>
    /// (<c>services.AddWmsScannerSetup();</c>); mehrfacher Aufruf ändert nichts.
    /// </summary>
    public static IServiceCollection AddWmsScannerSetup(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IScannerSetupReader, ScannerSetupReader>();
        return services;
    }
}
