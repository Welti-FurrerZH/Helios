using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Helios.Modules.Warehouse.Infrastructure.Wms.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Clients;

/// <summary>
/// Registrierung des Stammdaten-Servers (Paket WS): Lesesichten, Lagerkunden-Verzeichnis, Benutzer-Standorte,
/// Kundenartikel-Katalog und Preisregel. Befehle und Abfragen findet MediatR in der Anwendungsschicht; Repositories,
/// <c>IWmsFileStore</c>, <c>WmsSettings</c> und die Ports registriert <c>AddWmsFoundation()</c> (WK), vor diesem Aufruf.
/// </summary>
public static class WmsMasterDataRegistration
{
    public static IServiceCollection AddWmsMasterData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IWmsClientReadStore, WmsClientReadStore>();
        services.TryAddScoped<IWmsItemReadStore, WmsItemReadStore>();
        services.TryAddScoped<IWmsPricingStore, WmsPricingStore>();
        services.TryAddScoped<IWmsClientDirectory, WmsClientDirectory>();
        services.TryAddScoped<IWmsUserSettings, WmsUserSettings>();
        services.TryAddScoped<WmsItemCatalog>();
        services.TryAddScoped<IWmsItemCatalog>(provider => provider.GetRequiredService<WmsItemCatalog>());
        services.TryAddScoped<IWmsPriceCalculator, WmsPriceCalculator>();
        return services;
    }
}
