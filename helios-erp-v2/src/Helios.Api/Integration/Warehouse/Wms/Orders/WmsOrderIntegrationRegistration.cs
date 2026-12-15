using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Adapter der Lageraufträge im Host (Paket WA; Entwurf «WMS-Kern» 6.1, 8.7). Aufgerufen aus
/// <c>WmsIntegrationRegistration.AddWarehouseWmsIntegration</c> (Zeile im Bericht): <c>services.AddWmsOrderAdapters();</c>.
/// <see cref="IWmsDocumentArchive"/> hat noch keinen Anbieter; dort bleibt die Ersatz-Umsetzung (Ablage
/// <c>wms_task_documents</c>). Mehrfacher Aufruf ändert nichts.
/// </summary>
public static class WmsOrderIntegrationRegistration
{
    public static IServiceCollection AddWmsOrderAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(ServiceDescriptor.Scoped<IWmsOrderGateway, WmsOrderGatewayAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IWmsDossierGateway, WmsDossierGatewayAdapter>());
        return services;
    }
}
