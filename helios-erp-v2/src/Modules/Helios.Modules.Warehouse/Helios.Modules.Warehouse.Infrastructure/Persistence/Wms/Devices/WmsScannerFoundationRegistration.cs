using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;

/// <summary>Registrierung des Scanner-Kerns (Paket S1; Entwurf «Scanner-App» 8.2, 8.8).</summary>
public static class WmsScannerFoundationRegistration
{
    /// <summary>
    /// Repositories der Scanlisten und Artikelnummer-Regeln, Erkennung, Sicht der Liste und die Vorgaben der
    /// Einstellungen (<see cref="WmsScannerSettings"/>; der Host ersetzt sie durch die gelesenen Werte). Die Regeln der
    /// Funktionen melden S3 und S4 an (<see cref="IScanFunctionPolicy"/>). Aufgerufen aus
    /// <c>DependencyInjection.AddWarehouseInfrastructure</c> (<c>services.AddWmsScannerFoundation();</c>); mehrfacher
    /// Aufruf ändert nichts.
    /// </summary>
    public static IServiceCollection AddWmsScannerFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IScanDraftRepository, ScanDraftRepository>();
        services.TryAddScoped<IBarcodeRuleRepository, BarcodeRuleRepository>();
        services.TryAddScoped<IScanClassifier, ScanClassifier>();
        services.TryAddScoped<IScanDraftViews, ScanDraftViews>();
        services.TryAddSingleton(new WmsScannerSettings());
        return services;
    }
}
