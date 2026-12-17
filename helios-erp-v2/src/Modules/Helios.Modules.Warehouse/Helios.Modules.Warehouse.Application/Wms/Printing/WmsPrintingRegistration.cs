using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>Einträge des Drucks der WMS-Masken (Paket OD); die Zeile trägt der Koordinator in die Infrastruktur ein.</summary>
public static class WmsPrintingRegistration
{
    /// <summary>
    /// Port P-WD1 mit Ersatz-Umsetzung (der Host ersetzt sie durch den Adapter), Vorgaben der Einstellungen (der Host
    /// ersetzt sie durch die gelesenen), Lieferschein-Setzer und Bestätigungs-PDF für Teil 4.
    /// </summary>
    public static IServiceCollection AddWmsDeskPrinting(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IWmsTaskPaperSource, UnavailableWmsTaskPaperSource>();
        services.TryAddSingleton(WmsDeskSettings.Default);
        services.TryAddScoped<WmsDeliveryNotePrinter>();
        services.TryAddScoped<IWmsOrderConfirmationDocument, WmsOrderConfirmationDocument>();
        return services;
    }
}
