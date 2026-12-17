using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Infrastructure.Wms.Locations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

/// <summary>Registrierung des Pakets WL (Lagerorte, Seriennummern, Historie; Entwurf «WMS-Kern» 6.3, 6.6, 8.5).</summary>
public static class WmsSerialsRegistration
{
    /// <summary>
    /// Leser und Verträge von WL, der Port des Mietkontos (ersetzt die Ersatz-Umsetzung; muss deshalb nach
    /// <c>AddRentalPersistence()</c> stehen) und der Hintergrunddienst <see cref="WmsJobsWorker"/>. <c>WmsSettings</c>,
    /// die Repositories und <c>IWmsLocationReader</c> registriert der Kern (WK); <c>IBackgroundRunner</c> der Host.
    /// </summary>
    public static IServiceCollection AddWmsSerials(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Lagerorte.
        services.TryAddScoped<IWmsLocationCodes, WmsLocationCodes>();
        services.TryAddScoped<IWmsLocationAdmin, WmsLocationAdmin>();
        services.TryAddScoped<IWmsLocationUsage, WmsLocationUsage>();

        // Seriennummern.
        services.TryAddScoped<IWmsScanLookup, WmsScanLookup>();
        services.TryAddScoped<IWmsSerialReader, WmsSerialReader>();
        services.TryAddScoped<IWmsSerialQueries, WmsSerialQueries>();
        services.TryAddScoped<IWmsSerialDeviationReader, WmsSerialDeviationReader>();
        services.TryAddScoped<IWmsSerialAlignReader, WmsSerialAlignReader>();
        services.TryAddScoped<IWmsSerialAlignGuard, WmsSerialAlignGuard>();
        services.Replace(ServiceDescriptor.Scoped<IRentSerialNumbers, WmsRentSerialNumbers>());

        // Historie und Hintergrunddienst.
        services.TryAddScoped<IWmsStockHistorySource, WmsStockHistorySource>();
        services.TryAddScoped<IWmsStockHistoryReader, WmsStockHistoryReader>();
        services.AddHostedService<WmsJobsWorker>();
        return services;
    }
}
