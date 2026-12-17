using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

/// <summary>
/// Registrierung der Aufträge am Scanner (Paket S3; Entwurf «Scanner-App» 8.3, 8.8): die Regeln «Auftrag Auslagern» und
/// «Auftrag Einlagern» und der Haken, der beim Lösen einer Sperre die Scanliste verwirft. Befehle und Abfragen findet
/// MediatR. Der Haken ersetzt den Ersatz von Teil 1 (<see cref="NoWmsTaskReleaseHook"/>) unabhängig von der Reihenfolge
/// der Aufrufe. Mehrfacher Aufruf ändert nichts.
/// </summary>
public static class ScannerOrdersRegistration
{
    public static IServiceCollection AddWmsScannerOrders(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, OrderIssuePolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, OrderReceiptPolicy>());
        services.Replace(ServiceDescriptor.Scoped<IWmsTaskReleaseHook, ScanDraftReleaseHook>());
        return services;
    }
}
