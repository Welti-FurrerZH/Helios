using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders.Portal;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Orders;

/// <summary>
/// Registrierung der Lageraufträge (Paket WA; Entwurf «WMS-Kern» 8.2, 8.7): Leser, Verträge für die Teile 2 bis 5 und
/// die Handbuchung, Ablauf über die Ports, Abgleich der Nachmeldungen im Hintergrund (WR-61). Befehle und Abfragen findet
/// MediatR in der Anwendungsschicht; die Ports mit Ersatz registriert <c>AddWmsFoundation()</c> (WK), die Adapter der Host.
/// Die Portalaufträge (Teil 4 B-4, B-5; Paket WAP) stehen mit <c>AddScoped</c>, damit der Ersatz von
/// <c>AddWmsPortalOrders()</c> (TryAdd) nicht greift; mehrfacher Aufruf ersetzt sie, statt sie doppelt einzutragen.
/// </summary>
public static class WmsOrdersRegistration
{
    public static IServiceCollection AddWmsOrders(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IWmsOrderReader, WmsOrderReader>();
        services.TryAddScoped<WmsTaskDirectory>();
        services.TryAddScoped<IWmsTaskDirectory>(provider => provider.GetRequiredService<WmsTaskDirectory>());
        services.TryAddScoped<IWmsOrderLines>(provider => provider.GetRequiredService<WmsTaskDirectory>());
        services.TryAddScoped<WmsDeviceOrders>();
        services.TryAddScoped<IWmsDeviceOrders>(provider => provider.GetRequiredService<WmsDeviceOrders>());
        services.TryAddScoped<WmsOrderService>();
        services.TryAddScoped<IWmsDeliveryNoteData, WmsDeliveryNoteSource>();
        services.TryAddScoped<IWmsAvailableStock, WmsAvailableStock>();
        services.TryAddScoped<IWmsTaskDocumentStore, WmsTaskDocumentStore>();
        services.TryAddScoped<IWmsTaskReleaseHook, NoWmsTaskReleaseHook>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWmsIntervalJob, WmsTaskStatusSyncJob>());
        services.TryAddScoped<IWmsOrderPortalDataStore, WmsOrderPortalDataStore>();
        services.Replace(ServiceDescriptor.Scoped<IWmsPortalOrderIntake, WmsPortalOrderIntake>());
        services.Replace(ServiceDescriptor.Scoped<IWmsPortalOrderDirectory, WmsPortalOrderDirectory>());
        return services;
    }
}

/// <summary>Abgleich der Nachmeldungen (WR-61) alle <c>SyncIntervalMinutes</c> über <see cref="WmsJobsWorker"/>.</summary>
internal sealed class WmsTaskStatusSyncJob : IWmsIntervalJob
{
    /// <inheritdoc />
    public string Name => "wms-task-sync";

    /// <inheritdoc />
    public IReadOnlyList<string> Permissions { get; } = [WmsPermissions.Administrator];

    /// <inheritdoc />
    public async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var sender = services.GetRequiredService<ISender>();
        var result = await sender.Send(new SyncWmsTaskStatuses(WmsOrderLimits.MaxSyncTake), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            var codes = string.Join(", ", result.Errors.Select(error => error is Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
            throw new InvalidOperationException($"WMS-Abgleich der Etappen: gescheitert ({codes}).");
        }
    }
}
