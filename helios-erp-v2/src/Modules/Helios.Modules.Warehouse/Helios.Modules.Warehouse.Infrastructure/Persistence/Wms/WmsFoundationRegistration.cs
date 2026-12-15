using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

/// <summary>Registrierung des WMS-Kerns (Paket WK; Entwurf «WMS-Kern» 8.2, 8.3).</summary>
public static class WmsFoundationRegistration
{
    /// <summary>
    /// Repositories, Leser, Zähler und Dateiablage des WMS-Kerns, die Vorgaben der Einstellungen, die
    /// Ersatz-Umsetzungen der drei Ports in <c>…Application/Wms/Common/Ports/</c> und der leere Haken
    /// <see cref="IWmsTaskReleaseHook"/>. Aufgerufen aus <c>DependencyInjection.AddWarehouseInfrastructure</c>
    /// (<c>services.AddWmsFoundation();</c>). Mehrfacher Aufruf ändert nichts; die Adapter des Hosts und Teil 3 ersetzen
    /// die Ports bzw. den Haken danach.
    /// </summary>
    public static IServiceCollection AddWmsFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IWmsClientRepository, WmsClientRepository>();
        services.TryAddScoped<IWmsItemRepository, WmsItemRepository>();
        services.TryAddScoped<ISerialNumberRepository, SerialNumberRepository>();
        services.TryAddScoped<IWmsBookingRepository, WmsBookingRepository>();
        services.TryAddScoped<IWmsRelocationRepository, WmsRelocationRepository>();
        services.TryAddScoped<IWmsOrderRepository, WmsOrderRepository>();
        services.TryAddScoped<IWmsPriceModelRepository, WmsPriceModelRepository>();
        services.TryAddScoped<IWmsHistoryRepository, WmsHistoryRepository>();
        services.TryAddScoped<IWmsUserSettingRepository, WmsUserSettingRepository>();
        services.TryAddScoped<IWmsLegacyKeyStore, WmsLegacyKeyStore>();

        services.TryAddScoped<IWmsItemReader, WmsItemReader>();
        services.TryAddScoped<IWmsLocationReader, WmsLocationReader>();
        services.TryAddScoped<WarehouseCounterStore>();
        services.TryAddScoped<IWmsCounter, WmsSerialLabelCounter>();
        services.TryAddScoped<IWmsFileStore, DatabaseWmsFileStore>();

        services.TryAddSingleton(WmsSettings.Default);

        // Ersatz-Umsetzungen; die Adapter des Hosts (WA) und Teil 3 ersetzen sie.
        services.TryAddScoped<IWmsOrderGateway, UnavailableWmsOrderGateway>();
        services.TryAddScoped<IWmsDossierGateway, UnavailableWmsDossierGateway>();
        services.TryAddScoped<IWmsDocumentArchive, UnavailableWmsDocumentArchive>();
        services.TryAddScoped<IWmsTaskReleaseHook, NoWmsTaskReleaseHook>();

        return services;
    }
}
